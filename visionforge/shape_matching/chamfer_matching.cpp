#include "chamfer_matching.hpp"

#include <algorithm>
#include <cmath>
#include <limits>
#include <queue>
#include <stdexcept>
#include <vector>

namespace visionforge::v1::shape_matching
{
namespace
{
struct gray_image
{
    int width = 0;
    int height = 0;
    std::vector<unsigned char> pixels;
};

gray_image to_gray(const image& source, const char* what)
{
    const auto width = source.width();
    const auto height = source.height();
    if (width < 3 || height < 3)
        throw std::invalid_argument(std::string(what) + " must be at least 3 x 3 pixels");
    const auto channels = source.channel();
    if (channels != 1 && channels != 3 && channels != 4)
        throw std::invalid_argument(std::string(what) + " must have 1, 3 or 4 channels");

    gray_image gray;
    gray.width = static_cast<int>(width);
    gray.height = static_cast<int>(height);
    gray.pixels.resize(width * height);
    const auto* pixels = source.data();
    const auto stride = source.stride();
    for (std::size_t y = 0; y < height; ++y)
    {
        const auto* row = pixels + y * stride;
        for (std::size_t x = 0; x < width; ++x)
        {
            const auto* px = row + x * channels;
            unsigned int value = px[0];
            if (channels >= 3)
                value = (static_cast<unsigned int>(px[0]) + px[1] + px[2]) / 3;
            gray.pixels[y * width + x] = static_cast<unsigned char>(value);
        }
    }
    return gray;
}

int otsu_threshold(const gray_image& gray)
{
    std::size_t histogram[256] = {};
    for (const auto v : gray.pixels)
        ++histogram[v];
    const auto total = gray.pixels.size();
    double sum_all = 0.0;
    for (int i = 0; i < 256; ++i)
        sum_all += static_cast<double>(i) * static_cast<double>(histogram[i]);

    double sum_back = 0.0;
    std::size_t count_back = 0;
    double best_variance = -1.0;
    int best = 127;
    for (int i = 0; i < 256; ++i)
    {
        count_back += histogram[i];
        if (count_back == 0)
            continue;
        const auto count_fore = total - count_back;
        if (count_fore == 0)
            break;
        sum_back += static_cast<double>(i) * static_cast<double>(histogram[i]);
        const double mean_back = sum_back / static_cast<double>(count_back);
        const double mean_fore = (sum_all - sum_back) / static_cast<double>(count_fore);
        const double diff = mean_back - mean_fore;
        const double variance = static_cast<double>(count_back) * static_cast<double>(count_fore) * diff * diff;
        if (variance > best_variance)
        {
            best_variance = variance;
            best = i;
        }
    }
    return best;
}

// Binarised edge map plus the contour extraction: chamfer matching scores
// against thin boundaries, not filled regions, so keep only foreground pixels
// with a background 4-neighbour.
std::vector<unsigned char> edge_map(const gray_image& gray, int threshold)
{
    const int w = gray.width;
    const int h = gray.height;
    std::vector<unsigned char> binary(static_cast<std::size_t>(w * h), 0);
    for (int y = 0; y < h; ++y)
        for (int x = 0; x < w; ++x)
            binary[static_cast<std::size_t>(y * w + x)] =
                gray.pixels[static_cast<std::size_t>(y * w + x)] > static_cast<unsigned char>(threshold) ? 255 : 0;

    std::vector<unsigned char> contour(binary.size(), 0);
    for (int y = 0; y < h; ++y)
    {
        for (int x = 0; x < w; ++x)
        {
            const auto idx = static_cast<std::size_t>(y * w + x);
            if (binary[idx] == 0)
                continue;
            // 크롭 경계의 전경 픽셀은 윤곽으로 세우지 않는다 — 그 경계선은 소스에
            // 없는 유령 엣지다(자른 줄은 객체 가장자리가 아니라 템플릿 테두리).
            // 경계 접한 전경은 주변 정보가 없어 판단 불가이므로 윤곽에서 제외한다.
            const bool interior = x > 0 && x < w - 1 && y > 0 && y < h - 1;
            const bool touches_background = interior
                && (binary[idx - 1] == 0 || binary[idx + 1] == 0
                    || binary[idx - static_cast<std::size_t>(w)] == 0
                    || binary[idx + static_cast<std::size_t>(w)] == 0);
            if (touches_background)
                contour[idx] = 255;
        }
    }
    return contour;
}

struct point
{
    double x = 0.0;
    double y = 0.0;
};

struct corners
{
    point top_left;
    point top_right;
    point bottom_left;
    point bottom_right;
};

point rotate_point(const point& p, double radians)
{
    const double c = std::cos(radians);
    const double s = std::sin(radians);
    // Image coordinates have y down, so the standard rotation reads as
    // clockwise-positive -- the same convention as gradient matching.
    return { p.x * c - p.y * s, p.x * s + p.y * c };
}

double normalize_angle(double degrees)
{
    double a = std::fmod(degrees + 180.0, 360.0);
    if (a < 0.0)
        a += 360.0;
    return a - 180.0;
}

// Endpoint rules mirror gradient matching: min == max searches that single
// angle, a range that the step does not divide exactly still includes the
// closing angle, and duplicate wrap-around angles are dropped.
std::vector<double> make_angles(const chamfer_match_options& options)
{
    std::vector<double> angles;
    if (options.rotation_min_degrees == options.rotation_max_degrees)
    {
        angles.push_back(options.rotation_min_degrees);
        return angles;
    }
    const double span = options.rotation_max_degrees - options.rotation_min_degrees;
    const auto count = static_cast<std::size_t>(std::floor(span / options.rotation_step_degrees));
    angles.reserve(count + 2);
    for (std::size_t i = 0; i <= count; ++i)
        angles.push_back(options.rotation_min_degrees
                         + options.rotation_step_degrees * static_cast<double>(i));
    const double last = angles.back();
    if (last < options.rotation_max_degrees)
        angles.push_back(options.rotation_max_degrees);

    std::vector<double> unique;
    unique.reserve(angles.size());
    for (const double angle : angles)
    {
        const double normalized = normalize_angle(angle);
        const bool seen = std::any_of(unique.begin(), unique.end(),
            [normalized](double a) { return std::abs(normalize_angle(a - normalized)) < 1e-9; });
        if (!seen)
            unique.push_back(normalized);
    }
    if (unique.size() > 4096)
        throw std::invalid_argument("Chamfer rotation list exceeds 4096 angles; widen the step");
    return unique;
}

void validate_options(const chamfer_match_options& value)
{
    if (value.pyramid_levels < 1 || value.pyramid_levels > 16)
        throw std::invalid_argument("Chamfer pyramid_levels must be in 1..16");
    if (!std::isfinite(value.rotation_min_degrees) || !std::isfinite(value.rotation_max_degrees)
        || !std::isfinite(value.rotation_step_degrees))
        throw std::invalid_argument("Chamfer rotation options must be finite");
    if (value.rotation_min_degrees < -360.0 || value.rotation_max_degrees > 360.0
        || value.rotation_min_degrees > value.rotation_max_degrees
        || value.rotation_max_degrees - value.rotation_min_degrees > 360.0)
        throw std::invalid_argument("Chamfer rotation range must be within -360..360, min <= max, span <= 360");
    if (!(value.rotation_step_degrees > 0.0))
        throw std::invalid_argument("Chamfer rotation_step_degrees must be above 0");
    if (!(value.minimum_score > 0.0) || value.minimum_score > 1.0)
        throw std::invalid_argument("Chamfer minimum_score must be in (0, 1]");
    if (!std::isfinite(value.maximum_distance) || value.maximum_distance <= 0.0
        || value.maximum_distance > 10000.0)
        throw std::invalid_argument("Chamfer maximum_distance must be in (0, 10000] pixels");
    if (!std::isfinite(value.edge_threshold) || value.edge_threshold < 0.0 || value.edge_threshold > 255.0)
        throw std::invalid_argument("Chamfer edge_threshold must be 0 (Otsu) or in 1..255");
    if (value.maximum_points < 4 || value.maximum_points > 65536)
        throw std::invalid_argument("Chamfer maximum_points must be in 4..65536");
    if (value.scan_points < 1 || value.scan_points > value.maximum_points)
        throw std::invalid_argument("Chamfer scan_points must be in 1..maximum_points");
    if (value.search_step < 1 || value.search_step > 256)
        throw std::invalid_argument("Chamfer search_step must be in 1..256");
    if (value.search_step > 1
        && value.refine_position_radius * 2 < value.search_step)
        throw std::invalid_argument("Chamfer refine_position_radius cannot recover the search_step gap; raise it or lower search_step");
    if (value.angle_scan_step < 1 || value.angle_scan_step > 256)
        throw std::invalid_argument("Chamfer angle_scan_step must be in 1..256");
    if (value.angle_scan_step > 1
        && value.refine_angle_steps * 2 < value.angle_scan_step)
        throw std::invalid_argument("Chamfer refine_angle_steps cannot recover the angle_scan_step gap; raise it or lower angle_scan_step");
    if (value.candidate_count < 1 || value.candidate_count > 4096)
        throw std::invalid_argument("Chamfer candidate_count must be in 1..4096");
    if (value.refine_position_radius > 256 || value.refine_angle_steps > 256)
        throw std::invalid_argument("Chamfer refine window is out of range (radius <= 256, steps <= 256)");
    if (value.max_matches < 1 || value.max_matches > 65536)
        throw std::invalid_argument("Chamfer max_matches must be in 1..65536");
    if (value.nms_radius > 4096)
        throw std::invalid_argument("Chamfer nms_radius must be in 0..4096");
    if (!std::isfinite(value.nms_angle_degrees) || value.nms_angle_degrees <= 0.0
        || value.nms_angle_degrees > 360.0)
        throw std::invalid_argument("Chamfer nms_angle_degrees must be in (0, 360]");
    if (value.position_nms && (value.position_nms_radius < 1 || value.position_nms_radius > 4096))
        throw std::invalid_argument("Chamfer position_nms_radius must be in 1..4096 when position NMS is on");
}

// One min-pool step. The distance field is smooth enough that downsampling
// keeps its shape (thin edges would not survive the same treatment).
void downsample_min(const std::vector<float>& src, int width, int height,
                    std::vector<float>& dst, int& out_width, int& out_height)
{
    out_width = std::max(1, width / 2);
    out_height = std::max(1, height / 2);
    dst.assign(static_cast<std::size_t>(out_width * out_height),
               std::numeric_limits<float>::infinity());
    for (int y = 0; y < height; ++y)
    {
        for (int x = 0; x < width; ++x)
        {
            const auto value = src[static_cast<std::size_t>(y * width + x)];
            const int oy = std::min(y / 2, out_height - 1);
            const int ox = std::min(x / 2, out_width - 1);
            float& slot = dst[static_cast<std::size_t>(oy * out_width + ox)];
            if (value < slot)
                slot = value;
        }
    }
}

// 1 - clamped mean distance / ceiling. Out-of-bounds poses score 0 (the
// rotated template must fit the source, same contract as gradient matching).
// scale converts template offsets (original-resolution pixels) into this
// field's pixels: a downsampled level shrinks the template along with the map.
double score_pose(const std::vector<float>& field, int width, int height,
                  const std::vector<point>& points, double scale,
                  double cx, double cy, double ceiling, std::size_t limit)
{
    const std::size_t count = std::min(limit, points.size());
    if (count == 0)
        return 0.0;
    double sum = 0.0;
    const double budget = ceiling * static_cast<double>(count);
    for (std::size_t i = 0; i < count; ++i)
    {
        const int px = static_cast<int>(std::lround(cx + points[i].x * scale));
        const int py = static_cast<int>(std::lround(cy + points[i].y * scale));
        if (px < 0 || py < 0 || px >= width || py >= height)
            return 0.0;
        const float distance = field[static_cast<std::size_t>(py * width + px)];
        if (std::isfinite(distance))
            sum += distance < ceiling ? static_cast<double>(distance) : ceiling;
        else
            sum += ceiling;   // field with no source edges at all
        if (sum >= budget)
            return 0.0;       // mean already at the ceiling: cannot score above 0
    }
    return 1.0 - sum / budget;
}

struct scan_candidate
{
    std::size_t angle_index = 0;
    double x = 0.0;
    double y = 0.0;
    double score = 0.0;
};

// Keeps the K best entries (min-heap on score: the weakest is on top).
struct worse_candidate
{
    bool operator()(const scan_candidate& a, const scan_candidate& b) const noexcept
    {
        return a.score > b.score;
    }
};
} // namespace

struct chamfer_matcher::impl
{
    chamfer_match_options options;
    bool template_set = false;
    int template_width = 0;
    int template_height = 0;
    std::size_t built_pyramid_levels = 0;
    std::size_t built_points = 0;
    chamfer_match_options built_options;   // the bundle the cache was built with
    double half_diagonal = 0.0;
    std::vector<double> angles;
    // Per angle: full point set and the subset the coarse scan uses,
    // offsets from the template center; plus that angle's corner box.
    std::vector<std::vector<point>> rotated;
    std::vector<std::vector<point>> rotated_scan;
    std::vector<corners> rotated_corners;
};

chamfer_matcher::chamfer_matcher(const chamfer_match_options& options)
    : impl_(std::make_unique<impl>())
{
    validate_options(options);
    impl_->options = options;
}

chamfer_matcher::~chamfer_matcher() noexcept = default;

chamfer_matcher::chamfer_matcher(const chamfer_matcher& other)
    : impl_(std::make_unique<impl>(*other.impl_))
{
}

chamfer_matcher& chamfer_matcher::operator=(const chamfer_matcher& other)
{
    if (this != &other)
        impl_ = std::make_unique<impl>(*other.impl_);
    return *this;
}

chamfer_matcher::chamfer_matcher(chamfer_matcher&& other) noexcept
    : impl_(std::move(other.impl_))
{
}

chamfer_matcher& chamfer_matcher::operator=(chamfer_matcher&& other) noexcept
{
    if (this != &other)
        impl_ = std::move(other.impl_);
    return *this;
}

void chamfer_matcher::set_template(const image& template_image)
{
    const gray_image gray = to_gray(template_image, "Chamfer template");
    const int threshold = impl_->options.edge_threshold > 0.0
        ? static_cast<int>(impl_->options.edge_threshold)
        : otsu_threshold(gray);
    const auto contour = edge_map(gray, threshold);

    const double center_x = (static_cast<double>(gray.width) - 1.0) / 2.0;
    const double center_y = (static_cast<double>(gray.height) - 1.0) / 2.0;

    std::vector<point> all;
    all.reserve(contour.size() / 8);
    for (int y = 0; y < gray.height; ++y)
    {
        for (int x = 0; x < gray.width; ++x)
        {
            if (contour[static_cast<std::size_t>(y * gray.width + x)] != 0)
                all.push_back({ static_cast<double>(x) - center_x,
                                static_cast<double>(y) - center_y });
        }
    }
    if (all.size() < 4)
        throw std::invalid_argument(
            "Chamfer template produced fewer than 4 edge points; lower edge_threshold "
            "or register a template with visible boundaries");

    // Even decimation to maximum_points: points are the per-pose cost.
    std::vector<point> base;
    if (all.size() <= impl_->options.maximum_points)
    {
        base = std::move(all);
    }
    else
    {
        base.reserve(impl_->options.maximum_points);
        const double stride = static_cast<double>(all.size())
                            / static_cast<double>(impl_->options.maximum_points);
        double cursor = 0.0;
        while (cursor < static_cast<double>(all.size())
               && base.size() < impl_->options.maximum_points)
        {
            base.push_back(all[static_cast<std::size_t>(cursor)]);
            cursor += stride;
        }
    }

    std::vector<point> scan_subset;
    if (base.size() <= impl_->options.scan_points)
    {
        scan_subset = base;
    }
    else
    {
        scan_subset.reserve(impl_->options.scan_points);
        const double stride = static_cast<double>(base.size())
                            / static_cast<double>(impl_->options.scan_points);
        double cursor = 0.0;
        while (cursor < static_cast<double>(base.size())
               && scan_subset.size() < impl_->options.scan_points)
        {
            scan_subset.push_back(base[static_cast<std::size_t>(cursor)]);
            cursor += stride;
        }
    }

    auto angles = make_angles(impl_->options);
    std::vector<std::vector<point>> rotated;
    std::vector<std::vector<point>> rotated_scan;
    std::vector<corners> rotated_corners;
    rotated.reserve(angles.size());
    rotated_scan.reserve(angles.size());
    rotated_corners.reserve(angles.size());

    const corners template_corners{
        { -center_x, -center_y },
        { static_cast<double>(gray.width - 1) - center_x, -center_y },
        { -center_x, static_cast<double>(gray.height - 1) - center_y },
        { static_cast<double>(gray.width - 1) - center_x,
          static_cast<double>(gray.height - 1) - center_y }
    };

    for (const double angle : angles)
    {
        const double radians = angle * std::acos(-1.0) / 180.0;
        std::vector<point> full;
        full.reserve(base.size());
        for (const point& p : base)
            full.push_back(rotate_point(p, radians));
        std::vector<point> part;
        part.reserve(scan_subset.size());
        for (const point& p : scan_subset)
            part.push_back(rotate_point(p, radians));
        rotated.push_back(std::move(full));
        rotated_scan.push_back(std::move(part));
        rotated_corners.push_back(corners{
            rotate_point(template_corners.top_left, radians),
            rotate_point(template_corners.top_right, radians),
            rotate_point(template_corners.bottom_left, radians),
            rotate_point(template_corners.bottom_right, radians)
        });
    }

    impl_->template_width = gray.width;
    impl_->template_height = gray.height;
    impl_->built_pyramid_levels = impl_->options.pyramid_levels;
    impl_->built_points = base.size();
    impl_->built_options = impl_->options;
    impl_->half_diagonal = std::hypot(static_cast<double>(gray.width),
                                      static_cast<double>(gray.height)) / 2.0;
    impl_->angles = std::move(angles);
    impl_->rotated = std::move(rotated);
    impl_->rotated_scan = std::move(rotated_scan);
    impl_->rotated_corners = std::move(rotated_corners);
    impl_->template_set = true;
}

void chamfer_matcher::clear_template() noexcept
{
    impl_->template_set = false;
    impl_->template_width = 0;
    impl_->template_height = 0;
    impl_->built_pyramid_levels = 0;
    impl_->built_points = 0;
    impl_->half_diagonal = 0.0;
    impl_->angles.clear();
    impl_->rotated.clear();
    impl_->rotated_scan.clear();
    impl_->rotated_corners.clear();
}

bool chamfer_matcher::has_template() const noexcept
{
    return impl_->template_set;
}

chamfer_match_options chamfer_matcher::options() const noexcept
{
    return impl_->options;
}

void chamfer_matcher::set_options(const chamfer_match_options& value)
{
    validate_options(value);
    if (impl_->template_set)
    {
        // The rotation set, point decimation and pyramid depth are baked into
        // the cache; changing any of them means re-registering the template.
        const bool model_fields_same =
            value.pyramid_levels == impl_->built_options.pyramid_levels
            && value.maximum_points == impl_->built_options.maximum_points
            && value.scan_points == impl_->built_options.scan_points;
        const bool rotation_same =
            value.rotation_min_degrees == impl_->built_options.rotation_min_degrees
            && value.rotation_max_degrees == impl_->built_options.rotation_max_degrees
            && value.rotation_step_degrees == impl_->built_options.rotation_step_degrees;
        if (!model_fields_same || !rotation_same)
            throw std::invalid_argument(
                "Chamfer options that rebuild the model (pyramid levels, rotation set, "
                "point decimation) cannot change while a template is registered");
    }
    impl_->options = value;
}

std::vector<chamfer_rotation_corners> chamfer_matcher::rotated_template_corners() const
{
    std::vector<chamfer_rotation_corners> out;
    if (!impl_->template_set)
        return out;
    out.reserve(impl_->angles.size());
    for (std::size_t i = 0; i < impl_->angles.size(); ++i)
    {
        const corners& box = impl_->rotated_corners[i];
        out.push_back(chamfer_rotation_corners{
            impl_->angles[i],
            chamfer_match_point{ box.top_left.x, box.top_left.y },
            chamfer_match_point{ box.top_right.x, box.top_right.y },
            chamfer_match_point{ box.bottom_left.x, box.bottom_left.y },
            chamfer_match_point{ box.bottom_right.x, box.bottom_right.y }
        });
    }
    return out;
}

std::vector<chamfer_match_result> chamfer_matcher::match(const image& source) const
{
    if (!impl_->template_set)
        throw std::logic_error("Chamfer matcher has no template; call set_template() first");
    validate_options(impl_->options);

    const gray_image gray = to_gray(source, "Chamfer source image");
    const int threshold = impl_->options.edge_threshold > 0.0
        ? static_cast<int>(impl_->options.edge_threshold)
        : otsu_threshold(gray);
    const auto contour = edge_map(gray, threshold);

    image edge_image(static_cast<std::size_t>(gray.width),
                     static_cast<std::size_t>(gray.height), 1);
    auto* edge_pixels = edge_image.data();
    if (std::all_of(contour.begin(), contour.end(),
                    [](unsigned char v) { return v == 0; }))
        return {};   // nothing to measure against

    std::copy(contour.begin(), contour.end(), edge_pixels);
    const image distance = visionforge::utils::distance_image(edge_image);

    std::vector<float> coarsest;
    std::vector<std::vector<float>> levels;      // levels[0] = original resolution
    std::vector<int> level_width;
    std::vector<int> level_height;
    {
        const float* data = distance.data_f32();
        levels.emplace_back(data, data + static_cast<std::size_t>(gray.width * gray.height));
        level_width.push_back(gray.width);
        level_height.push_back(gray.height);
    }
    for (std::size_t level = 1; level < impl_->options.pyramid_levels; ++level)
    {
        std::vector<float> next;
        int nw = 0;
        int nh = 0;
        downsample_min(levels.back(), level_width.back(), level_height.back(), next, nw, nh);
        if (nw == level_width.back() && nh == level_height.back())
            break;   // already at the floor: no smaller map to scan
        levels.push_back(std::move(next));
        level_width.push_back(nw);
        level_height.push_back(nh);
    }
    const std::size_t last_level = levels.size() - 1;
    const auto& scan_field = levels[last_level];
    const int scan_width = level_width[last_level];
    const int scan_height = level_height[last_level];
    const double ceiling = impl_->options.maximum_distance;
    const auto angle_count = impl_->angles.size();
    // Offsets are original-resolution pixels; every level shrinks them by the
    // same ratio it shrinks the map.
    const double scan_scale = static_cast<double>(scan_width)
                            / static_cast<double>(level_width[0]);

    // Angle indices the coarse scan visits: every angle_scan_step-th plus the
    // closing angle when the stride does not land on it.
    std::vector<std::size_t> angle_indices;
    angle_indices.reserve(angle_count / impl_->options.angle_scan_step + 2);
    for (std::size_t i = 0; i < angle_count; i += impl_->options.angle_scan_step)
        angle_indices.push_back(i);
    if (angle_indices.back() != angle_count - 1)
        angle_indices.push_back(angle_count - 1);   // closing angle is always searched

    // Coarsest scan: stride grid, scan-point subset, best candidate_count kept.
    std::priority_queue<scan_candidate, std::vector<scan_candidate>, worse_candidate> frontier;
    const int stride = static_cast<int>(impl_->options.search_step);
    auto add_x_positions = [&](int width, auto&& emit)
    {
        for (int x = 0; x < width; x += stride)
            emit(x);
        if ((width - 1) % stride != 0)
            emit(width - 1);
    };
    for (int y = 0; y < scan_height; y += stride)
    {
        add_x_positions(scan_width, [&](int x)
        {
            for (const std::size_t angle_index : angle_indices)
            {
                const double score = score_pose(scan_field, scan_width, scan_height,
                                                impl_->rotated_scan[angle_index], scan_scale,
                                                static_cast<double>(x), static_cast<double>(y),
                                                ceiling, impl_->options.scan_points);
                if (score <= 0.0)
                    continue;
                if (frontier.size() < impl_->options.candidate_count)
                    frontier.push(scan_candidate{ angle_index, static_cast<double>(x),
                                                  static_cast<double>(y), score });
                else if (score > frontier.top().score)
                {
                    frontier.pop();
                    frontier.push(scan_candidate{ angle_index, static_cast<double>(x),
                                                  static_cast<double>(y), score });
                }
            }
        });
    }
    // Bottom row when the stride skipped it.
    if ((scan_height - 1) % stride != 0)
    {
        const int y = scan_height - 1;
        add_x_positions(scan_width, [&](int x)
        {
            for (const std::size_t angle_index : angle_indices)
            {
                const double score = score_pose(scan_field, scan_width, scan_height,
                                                impl_->rotated_scan[angle_index], scan_scale,
                                                static_cast<double>(x), static_cast<double>(y),
                                                ceiling, impl_->options.scan_points);
                if (score <= 0.0)
                    continue;
                if (frontier.size() < impl_->options.candidate_count)
                    frontier.push(scan_candidate{ angle_index, static_cast<double>(x),
                                                  static_cast<double>(y), score });
                else if (score > frontier.top().score)
                {
                    frontier.pop();
                    frontier.push(scan_candidate{ angle_index, static_cast<double>(x),
                                                  static_cast<double>(y), score });
                }
            }
        });
    }

    std::vector<scan_candidate> candidates;
    candidates.reserve(frontier.size());
    while (!frontier.empty())
    {
        candidates.push_back(frontier.top());
        frontier.pop();
    }

    // Walk toward the original resolution: each candidate doubles into the
    // finer level and searches its neighborhood (position radius, rotation
    // steps) on that level's field.
    const int radius = static_cast<int>(impl_->options.refine_position_radius);
    const int angle_radius = static_cast<int>(impl_->options.refine_angle_steps);
    for (std::size_t level = last_level; level-- > 0;)
    {
        const auto& field = levels[level];
        const int width = level_width[level];
        const int height = level_height[level];
        const double level_scale = static_cast<double>(width)
                                 / static_cast<double>(level_width[0]);
        // Candidates arrive in this level's finer-neighbour coordinates;
        // upscale by the real dimension ratio (halving floors odd sizes).
        const double upscale_x = static_cast<double>(width)
                               / static_cast<double>(level_width[level + 1]);
        const double upscale_y = static_cast<double>(height)
                               / static_cast<double>(level_height[level + 1]);
        std::vector<scan_candidate> next;
        next.reserve(candidates.size());
        for (const scan_candidate& candidate : candidates)
        {
            // 이 레벨 좌표계로 위치를 먼저 환산하고 이 레벨 필드로 점수를 다시 계산한다.
            // 코스 필드는 min-pool이라 거리를 과소평가해 점수가 부풀려진다. 그 점수를
            // 비교 기준으로 쓰면 보정이 항상 패배해 위치가 코스 공간(예: 175칸)에 남고,
            // 최종 점수는 원본 좌표 밖(-73px 등)을 찍어 전부 0이 된다.
            const double base_x = std::min(std::max(candidate.x * upscale_x, 0.0),
                                            static_cast<double>(width) - 1.0);
            const double base_y = std::min(std::max(candidate.y * upscale_y, 0.0),
                                            static_cast<double>(height) - 1.0);
            const std::size_t base_angle = candidate.angle_index;
            scan_candidate best{ base_angle, base_x, base_y,
                score_pose(field, width, height, impl_->rotated[base_angle], level_scale,
                           base_x, base_y, ceiling, impl_->options.scan_points) };
            for (int dy = -radius; dy <= radius; ++dy)
            {
                for (int dx = -radius; dx <= radius; ++dx)
                {
                    const double x = base_x + dx;
                    const double y = base_y + dy;
                    if (x < 0.0 || y < 0.0 || x >= width || y >= height)
                        continue;
                    const std::size_t angle_low = candidate.angle_index > static_cast<std::size_t>(angle_radius)
                        ? candidate.angle_index - static_cast<std::size_t>(angle_radius) : 0;
                    const std::size_t angle_high = std::min(
                        angle_count - 1, candidate.angle_index + static_cast<std::size_t>(angle_radius));
                    for (std::size_t a = angle_low; a <= angle_high; ++a)
                    {
                        const double score = score_pose(field, width, height,
                                                        impl_->rotated[a], level_scale,
                                                        x, y, ceiling,
                                                        impl_->options.scan_points);
                        if (score > best.score)
                            best = scan_candidate{ a, x, y, score };
                    }
                }
            }
            next.push_back(best);
        }
        candidates = std::move(next);
    }

    // Final score at the original resolution with the full point set.
    struct scored
    {
        std::size_t angle_index;
        double x;
        double y;
        double score;
    };
    std::vector<scored> results;
    results.reserve(candidates.size());
    const auto& final_field = levels[0];
    for (const scan_candidate& candidate : candidates)
    {
        const double score = score_pose(final_field, level_width[0], level_height[0],
                                        impl_->rotated[candidate.angle_index], 1.0,
                                        candidate.x, candidate.y, ceiling,
                                        impl_->rotated[candidate.angle_index].size());
        if (score >= impl_->options.minimum_score)
            results.push_back(scored{ candidate.angle_index, candidate.x, candidate.y, score });
    }
    std::sort(results.begin(), results.end(),
              [](const scored& a, const scored& b) { return a.score > b.score; });

    // Non-maximum suppression: angle window over the centre distance, then
    // the optional position-only pass, exactly as gradient matching does it.
    const double nms_radius = impl_->options.nms_radius != 0
        ? static_cast<double>(impl_->options.nms_radius)
        : impl_->half_diagonal;
    std::vector<scored> kept;
    kept.reserve(results.size());
    for (const scored& result : results)
    {
        bool duplicate = false;
        for (const scored& survivor : kept)
        {
            const double distance = std::hypot(survivor.x - result.x, survivor.y - result.y);
            if (impl_->options.position_nms
                && distance <= static_cast<double>(impl_->options.position_nms_radius))
            {
                duplicate = true;
                break;
            }
            if (distance > nms_radius)
                continue;
            double apart = std::abs(impl_->angles[result.angle_index]
                                    - impl_->angles[survivor.angle_index]);
            if (apart > 180.0)
                apart = 360.0 - apart;
            if (apart <= impl_->options.nms_angle_degrees)
            {
                duplicate = true;
                break;
            }
        }
        if (!duplicate)
        {
            kept.push_back(result);
            if (kept.size() >= impl_->options.max_matches)
                break;
        }
    }

    std::vector<chamfer_match_result> matches;
    matches.reserve(kept.size());
    for (const scored& result : kept)
    {
        chamfer_match_result match;
        match.found = true;
        match.x = result.x;
        match.y = result.y;
        match.angle_degrees = impl_->angles[result.angle_index];
        match.score = result.score;
        const corners& box = impl_->rotated_corners[result.angle_index];
        match.top_left = { result.x + box.top_left.x, result.y + box.top_left.y };
        match.top_right = { result.x + box.top_right.x, result.y + box.top_right.y };
        match.bottom_left = { result.x + box.bottom_left.x, result.y + box.bottom_left.y };
        match.bottom_right = { result.x + box.bottom_right.x, result.y + box.bottom_right.y };
        matches.push_back(match);
    }
    return matches;
}
} // namespace visionforge::v1::shape_matching
