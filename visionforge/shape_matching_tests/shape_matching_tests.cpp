#include "shape_matching.hpp"
#include "chamfer_matching.hpp"

#include <algorithm>
#include <cassert>
#include <chrono>
#include <cmath>
#include <cstdint>
#include <cstring>
#include <fstream>
#include <iostream>
#include <iterator>
#include <limits>
#include <stdexcept>
#include <string>
#include <type_traits>
#ifdef _MSC_VER
#include <crtdbg.h>
#endif
#include <utility>

namespace
{
using namespace visionforge::v1;
using namespace visionforge::v1::shape_matching;
constexpr double pi = 3.14159265358979323846;

void require(bool value, const char* message)
{
    if (!value)
        throw std::runtime_error(message);
}

template <typename exception, typename action>
void require_throws(action&& operation)
{
    try { operation(); }
    catch (const exception&) { return; }
    throw std::runtime_error("Expected exception was not thrown");
}

image pattern(std::size_t width = 25, std::size_t height = 23)
{
    image result(width, height, 1);
    for (std::size_t y = 3; y <= 18; ++y)
        for (std::size_t x = 4; x <= 7; ++x)
            result.data()[y * result.stride() + x] = 230;
    for (std::size_t y = 15; y <= 18; ++y)
        for (std::size_t x = 7; x <= 20; ++x)
            result.data()[y * result.stride() + x] = 230;
    for (std::size_t y = 5; y <= 8; ++y)
        for (std::size_t x = 16; x <= 19; ++x)
            result.data()[y * result.stride() + x] = 170;
    return result;
}

// Inverse-warp rendering is independent of the matcher's feature transform.
image scene(const image& model, double cx, double cy, double angle, std::size_t channels = 1)
{
    image result(96, 88, channels);
    const double c = std::cos(angle * pi / 180.0), s = std::sin(angle * pi / 180.0);
    const auto pixel = [&](int x, int y) {
        if (x < 0 || y < 0 || x >= static_cast<int>(model.width()) || y >= static_cast<int>(model.height()))
            return 0.0;
        return static_cast<double>(model.data()[static_cast<std::size_t>(y) * model.stride() + x]);
    };
    for (std::size_t y = 0; y < result.height(); ++y)
    {
        for (std::size_t x = 0; x < result.width(); ++x)
        {
            const double dx = static_cast<double>(x) - cx, dy = static_cast<double>(y) - cy;
            const double tx = c * dx + s * dy + (static_cast<double>(model.width()) - 1.0) / 2.0;
            const double ty = -s * dx + c * dy + (static_cast<double>(model.height()) - 1.0) / 2.0;
            const int ix = static_cast<int>(std::floor(tx)), iy = static_cast<int>(std::floor(ty));
            const double fx = tx - ix, fy = ty - iy;
            const double value = (1.0 - fy) * ((1.0 - fx) * pixel(ix, iy) + fx * pixel(ix + 1, iy))
                               + fy * ((1.0 - fx) * pixel(ix, iy + 1) + fx * pixel(ix + 1, iy + 1));
            const auto byte = static_cast<std::uint8_t>(std::clamp(std::lround(value), 0L, 255L));
            for (std::size_t channel = 0; channel < channels; ++channel)
                result.data()[y * result.stride() + x * channels + channel] = channel == 3 ? 37 : byte;
        }
    }
    return result;
}

void check_location(const gradient_match_result& match, double x, double y, double angle)
{
    std::cout << "match: " << match.found << " center=" << match.x << ',' << match.y
              << " angle=" << match.angle_degrees << " score=" << match.score << '\n';
    require(match.found, "Expected a match");
    require(std::hypot(match.x - x, match.y - y) <= 1.5, "Incorrect match position");
    require(std::abs(match.angle_degrees - angle) <= 5.0, "Incorrect match rotation");
    require(match.score >= 0.65 && match.score <= 1.0, "Invalid gradient score");
}

// match() now returns every object it found. These two let the existing
// assertions keep talking about one: the vector overload checks the best one,
// best_of() pulls it out for tests that compare poses field by field.
void check_location(const std::vector<gradient_match_result>& matches, double x, double y,
                    double angle)
{
    require(!matches.empty(), "Expected a match");
    check_location(matches.front(), x, y, angle);
}

gradient_match_result best_of(const std::vector<gradient_match_result>& matches)
{
    return matches.empty() ? gradient_match_result{} : matches.front();
}
void test_matching()
{
    auto model = pattern();
    gradient_match_options options;
    options.rotation_min_degrees = -45.0;
    options.rotation_max_degrees = 45.0;
    options.minimum_score = 0.65;
    gradient_matcher matcher(options);
    require(!matcher.has_template(), "Unexpected initial template");
    matcher.set_template(model);
    require(matcher.has_template(), "Template not retained");
    require(matcher.options().pyramid_levels == 3, "Options not retained");

    const auto rotated = scene(model, 54.0, 49.0, 30.0);
    check_location(matcher.match(rotated), 54.0, 49.0, 30.0);
    check_location(matcher.match(scene(model, 42.0, 39.0, -35.0)), 42.0, 39.0, -35.0);
    check_location(matcher.match(scene(model, 33.0, 31.0, 0.0)), 33.0, 31.0, 0.0);
    check_location(matcher.match(scene(model, 62.0, 52.0, 45.0, 3)), 62.0, 52.0, 45.0);
    check_location(matcher.match(scene(model, 42.0, 45.0, -45.0, 4)), 42.0, 45.0, -45.0);
    require(matcher.match(image(96, 88, 1)).empty(), "Blank source must not match");
    require(matcher.match(image(5, 5, 1)).empty(), "Oversized template must not match");

    options.pyramid_levels = 1;
    gradient_matcher exhaustive(options);
    exhaustive.set_template(model);
    const auto full = best_of(exhaustive.match(rotated));
    const auto refined = best_of(matcher.match(rotated));
    check_location(full, 54.0, 49.0, 30.0);
    require(refined.x == full.x && refined.y == full.y && refined.angle_degrees == full.angle_degrees
            && std::abs(refined.score - full.score) < 1e-12,
            "Pyramid refinement must evaluate the final pose in the original image");

    options.pyramid_levels = 2;
    gradient_matcher two_levels(options);
    two_levels.set_template(model);
    check_location(two_levels.match(rotated), 54.0, 49.0, 30.0);

    options.rotation_min_degrees = 12.0;
    options.rotation_max_degrees = 12.0;
    gradient_matcher fixed_angle(options);
    fixed_angle.set_template(model);
    const auto fixed = best_of(fixed_angle.match(scene(model, 50.0, 45.0, 12.0)));
    check_location(fixed, 50.0, 45.0, 12.0);
    require(fixed.angle_degrees == 12.0, "Rotation must respect fixed range");

    // Non-divisible ranges must include the maximum angle.
    options.rotation_min_degrees = 0.0;
    options.rotation_max_degrees = 17.0;
    options.rotation_step_degrees = 10.0;
    gradient_matcher endpoint(options);
    endpoint.set_template(model);
    const auto end = best_of(endpoint.match(scene(model, 50.0, 45.0, 17.0)));
    check_location(end, 50.0, 45.0, 17.0);
    require(end.angle_degrees == 17.0, "Maximum angle was not searched");

    // A linear brightness change preserves normalized gradient direction.
    options.pyramid_levels = 1;
    options.rotation_min_degrees = 0.0;
    options.rotation_max_degrees = 0.0;
    options.minimum_score = 0.95;
    gradient_matcher brightness(options);
    brightness.set_template(model);
    auto illuminated = scene(model, 33.0, 31.0, 0.0);
    for (std::size_t i = 0; i < illuminated.stride() * illuminated.height(); ++i)
        illuminated.data()[i] = static_cast<std::uint8_t>(illuminated.data()[i] / 2 + 20);
    const auto bright = best_of(brightness.match(illuminated));
    check_location(bright, 33.0, 31.0, 0.0);
    require(std::abs(bright.score - 1.0) < 1e-12, "Scoring must use gradient direction, not intensity");
    for (std::size_t i = 0; i < illuminated.stride() * illuminated.height(); ++i)
        illuminated.data()[i] = static_cast<std::uint8_t>(255 - illuminated.data()[i]);
    require(brightness.match(illuminated).empty(), "Reversed edge polarity must not receive a perfect score");
    options.minimum_score = 0.65;

    auto even_model = pattern(26, 24);
    options.rotation_min_degrees = 0.0;
    options.rotation_max_degrees = 0.0;
    options.pyramid_levels = 3;
    gradient_matcher even(options);
    even.set_template(even_model);
    check_location(even.match(scene(even_model, 50.5, 45.5, 0.0)), 50.5, 45.5, 0.0);

    const auto unrotated_scene = scene(model, 54.0, 49.0, 0.0);
    const auto template_roi = unrotated_scene.crop(42, 38, 25, 23);
    gradient_matcher roi_matcher(matcher.options());
    roi_matcher.set_template(template_roi);
    check_location(roi_matcher.match(rotated), 54.0, 49.0, 30.0);

    // Caller changes and failed retraining must not invalidate the cached template.
    auto copied = matcher;
    std::fill_n(model.data(), model.stride() * model.height(), std::uint8_t{0});
    require_throws<std::invalid_argument>([&] { matcher.set_template(model); });
    check_location(matcher.match(rotated), 54.0, 49.0, 30.0);
    matcher.clear_template();
    require(!matcher.has_template(), "Template was not cleared");
    check_location(copied.match(rotated), 54.0, 49.0, 30.0);
    auto moved = std::move(copied);
    require(!copied.has_template(), "Moved-from matcher must be empty");
    check_location(moved.match(rotated), 54.0, 49.0, 30.0);
    gradient_matcher assigned;
    assigned = moved;
    require(assigned.has_template(), "Copy assignment lost template");
    gradient_matcher move_assigned;
    move_assigned = std::move(assigned);
    require(move_assigned.has_template() && !assigned.has_template(), "Move assignment lost template");
}

void test_result_corners()
{
    // Inverse-transform reported corners into template coordinates to check both
    // their identities and their original-resolution extent after refinement.
    for (const std::size_t levels : {std::size_t{1}, std::size_t{3}})
    {
        for (const bool even : {false, true})
        {
            const auto model = even ? pattern(26, 24) : pattern();
            for (const double angle : {0.0, 30.0, -30.0, 90.0, -90.0, 180.0})
            {
                gradient_match_options options;
                options.pyramid_levels = levels;
                options.rotation_min_degrees = angle;
                options.rotation_max_degrees = angle;
                options.minimum_score = 0.65;
                gradient_matcher matcher(options);
                matcher.set_template(model);
                const double cx = even ? 50.5 : 50.0;
                const double cy = even ? 45.5 : 45.0;
                const auto result = best_of(matcher.match(scene(model, cx, cy, angle)));
                check_location(result, cx, cy, angle);
                const double c = std::cos(result.angle_degrees * pi / 180.0);
                const double s = std::sin(result.angle_degrees * pi / 180.0);
                const auto check_corner = [&](const gradient_match_point& point, double tx, double ty) {
                    const double dx = point.x - result.x, dy = point.y - result.y;
                    require(std::abs(c * dx + s * dy + (model.width() - 1.0) / 2.0 - tx) < 1e-9
                         && std::abs(-s * dx + c * dy + (model.height() - 1.0) / 2.0 - ty) < 1e-9,
                            "Incorrect rotated template corner");
                };
                check_corner(result.top_left, 0.0, 0.0);
                check_corner(result.top_right, model.width() - 1.0, 0.0);
                check_corner(result.bottom_left, 0.0, model.height() - 1.0);
                check_corner(result.bottom_right, model.width() - 1.0, model.height() - 1.0);

                require(matcher.match(image(96, 88, 1)).empty(),
                        "Blank source must return no matches");
            }
        }
    }
}

void test_validation()
{
    gradient_matcher matcher;
    require_throws<std::logic_error>([&] { (void)matcher.match(image(32, 32, 1)); });
    require_throws<std::invalid_argument>([&] { matcher.set_template(image{}); });
    require_throws<std::invalid_argument>([&] { matcher.set_template(image(25, 23, 2)); });
    require_throws<std::invalid_argument>([&] { matcher.set_template(image(25, 23, 1)); });
    require_throws<std::invalid_argument>([&] { matcher.set_template(pattern(25, 23)); matcher.set_template(image(5, 5, 1)); });
    require_throws<std::invalid_argument>([&] { (void)matcher.match(image{}); });
    require_throws<std::invalid_argument>([&] { (void)matcher.match(image(32, 32, 2)); });
    const auto invalid = [](gradient_match_options options) {
        require_throws<std::invalid_argument>([&] { gradient_matcher bad(options); });
    };
    gradient_match_options options;
    options.pyramid_levels = 0; invalid(options);
    options = {}; options.pyramid_levels = 17; invalid(options);
    options = {}; options.rotation_step_degrees = 0.0; invalid(options);
    options = {}; options.rotation_min_degrees = 45.0; options.rotation_max_degrees = -45.0; invalid(options);
    options = {}; options.rotation_step_degrees = 0.00001; invalid(options);
    options = {}; options.rotation_min_degrees = std::numeric_limits<double>::quiet_NaN(); invalid(options);
    options = {}; options.minimum_score = 1.1; invalid(options);
    options = {}; options.gradient_threshold = 0.0; invalid(options);
    options = {}; options.maximum_features = 0; invalid(options);
    options = {}; options.candidate_count = 0; invalid(options);
}
}

void test_full_rotation_range()
{
    // The rotation range is an option; exercise it explicitly at -180..180 with
    // every other option left at its default.
    const auto model = pattern();
    gradient_match_options options;
    options.rotation_min_degrees = -180.0;
    options.rotation_max_degrees = 180.0;
    gradient_matcher matcher(options);
    require(matcher.options().rotation_min_degrees == -180.0
         && matcher.options().rotation_max_degrees == 180.0,
            "Rotation range must be readable back from options()");
    matcher.set_template(model);

    // A full turn of 5 degree steps drops one endpoint: -180 and 180 describe the
    // same orientation, so the candidate list is -180..175.
    const auto corners = matcher.rotated_template_corners();
    require(corners.size() == 72, "Full 360 degree range must yield 72 candidates");
    require(corners.front().angle_degrees == -180.0, "Full range must start at -180");
    require(corners.back().angle_degrees == 175.0, "Full range must stop at 175");
    for (std::size_t i = 1; i < corners.size(); ++i)
        require(std::abs((corners[i].angle_degrees - corners[i - 1].angle_degrees) - 5.0) < 1e-12,
                "Full range candidates must stay 5 degrees apart");

    // Every other option is still at its default.
    require(matcher.options().pyramid_levels == 3
         && matcher.options().rotation_step_degrees == 5.0
         && matcher.options().minimum_score == 0.7
         && matcher.options().gradient_threshold == 8.0
         && matcher.options().maximum_features == 512
         && matcher.options().candidate_count == 32
         && matcher.options().refine_position_radius == 2
         && matcher.options().refine_angle_steps == 1,
            "Untouched options must keep their defaults");

    // Match across the whole circle. 180 is skipped: its grid slot is -180,
    // and the tolerance in check_location is an absolute degree difference.
    const double cx = 50.0, cy = 45.0;
    for (const double angle : {-180.0, -175.0, -135.0, -90.0, -45.0,
                               0.0, 30.0, 45.0, 90.0, 135.0, 175.0})
    {
        const auto result = best_of(matcher.match(scene(model, cx, cy, angle)));
        check_location(result, cx, cy, angle);
        require(result.score >= 0.7, "Full-range match must clear the default minimum_score");
    }
}

void test_rotation_corners()
{
    // No template yet: no rotations to report.
    gradient_matcher empty;
    require(empty.rotated_template_corners().empty(), "Empty matcher must report no rotation corners");

    const auto model = pattern();
    gradient_match_options options;
    options.rotation_min_degrees = -30.0;
    options.rotation_max_degrees = 30.0;
    options.rotation_step_degrees = 15.0;
    options.minimum_score = 0.65;
    gradient_matcher matcher(options);
    matcher.set_template(model);
    const auto corners = matcher.rotated_template_corners();
    // -30, -15, 0, 15, 30 -> five angles.
    require(corners.size() == 5, "Rotation corners must cover every configured angle");

    const double half_w = (model.width() - 1.0) / 2.0;
    const double half_h = (model.height() - 1.0) / 2.0;
    for (std::size_t i = 0; i < corners.size(); ++i)
    {
        require(std::abs(corners[i].angle_degrees - (-30.0 + 15.0 * static_cast<double>(i))) < 1e-12,
                "Rotation corner angles must follow the configured sequence");
        const double c = std::cos(corners[i].angle_degrees * pi / 180.0);
        const double s = std::sin(corners[i].angle_degrees * pi / 180.0);
        // Corners are template-center relative: rotate the unrotated offsets and compare.
        const auto check = [&](const gradient_match_point& point, double tx, double ty) {
            require(std::abs(point.x - (c * tx - s * ty)) < 1e-9
                 && std::abs(point.y - (s * tx + c * ty)) < 1e-9,
                    "Rotation corner does not match the rotation matrix");
        };
        check(corners[i].top_left, -half_w, -half_h);
        check(corners[i].top_right, half_w, -half_h);
        check(corners[i].bottom_left, -half_w, half_h);
        check(corners[i].bottom_right, half_w, half_h);
        // A box's diagonals stay equal length under rotation.
        const double d1 = std::hypot(corners[i].top_right.x - corners[i].bottom_left.x,
                                     corners[i].top_right.y - corners[i].bottom_left.y);
        const double d2 = std::hypot(corners[i].bottom_right.x - corners[i].top_left.x,
                                     corners[i].bottom_right.y - corners[i].top_left.y);
        require(std::abs(d1 - d2) < 1e-9 && std::abs(d1 - std::hypot(2.0 * half_w, 2.0 * half_h)) < 1e-9,
                "Rotation must preserve the template diagonal");
    }

    // Reported corners must agree with the winning match's translated corners.
    const auto result = best_of(matcher.match(scene(model, 54.0, 49.0, 15.0)));
    check_location(result, 54.0, 49.0, 15.0);
    std::size_t best = 0;
    for (std::size_t i = 0; i < corners.size(); ++i)
        if (std::abs(corners[i].angle_degrees - result.angle_degrees) < 1e-12)
            best = i;
    require(std::abs(corners[best].top_left.x + result.x - result.top_left.x) < 1e-9
         && std::abs(corners[best].top_left.y + result.y - result.top_left.y) < 1e-9,
            "Rotation corners must translate into the match result corners");

    // Clearing drops the cache along with the template.
    matcher.clear_template();
    require(matcher.rotated_template_corners().empty(), "Cleared matcher must report no rotation corners");
}

void test_refine_options()
{
    const auto model = pattern();
    const auto rotated = scene(model, 54.0, 49.0, 30.0);

    // Defaults keep the historical neighborhood: +/-2 px and +/-1 angle step.
    gradient_matcher defaults;
    require(defaults.options().refine_position_radius == 2
         && defaults.options().refine_angle_steps == 1,
            "Refine defaults must stay at 2 px and 1 angle step");

    // Widening the neighborhood still finds the same pose.
    gradient_match_options wide;
    wide.refine_position_radius = 4;
    wide.refine_angle_steps = 2;
    gradient_matcher wide_matcher(wide);
    wide_matcher.set_template(model);
    check_location(wide_matcher.match(rotated), 54.0, 49.0, 30.0);

    // A zero neighborhood skips local search entirely: refine scores only the
    // doubled coarse position at the coarse angle. That is valid input and must
    // run, but it can only succeed when the coarse level already landed on the
    // answer, so the pose itself is not guaranteed here.
    gradient_match_options pinned;
    pinned.refine_position_radius = 0;
    pinned.refine_angle_steps = 0;
    gradient_matcher pinned_matcher(pinned);
    pinned_matcher.set_template(model);
    const auto pinned_result = best_of(pinned_matcher.match(rotated));
    require(std::isfinite(pinned_result.score) && pinned_result.score >= 0.0
         && pinned_result.score <= 1.0,
            "Zero-radius refine must produce a finite score in range");

    // Out-of-range neighborhoods are rejected up front.
    using setter = void (*)(gradient_match_options&);
    const setter invalid[] = {
        [](gradient_match_options& o) { o.refine_position_radius = 257; },
        [](gradient_match_options& o) { o.refine_angle_steps = 4095; },
    };
    for (const auto bad : invalid)
    {
        gradient_match_options options;
        bad(options);
        require_throws<std::invalid_argument>([&] { gradient_matcher rejected(options); });
    }
}

void test_edge_count_threshold()
{
    const auto model = pattern();
    const auto source = scene(model, 54.0, 49.0, 30.0);

    // Default keeps the provable floor: drop only boxes holding no edge at all.
    gradient_matcher defaults;
    require(defaults.options().edge_count_threshold == 0,
            "Edge count threshold must default to 0");
    defaults.set_template(model);
    check_location(defaults.match(source), 54.0, 49.0, 30.0);

    // 1 asks for the same floor the default already applies.
    gradient_match_options one;
    one.edge_count_threshold = 1;
    gradient_matcher one_matcher(one);
    one_matcher.set_template(model);
    check_location(one_matcher.match(source), 54.0, 49.0, 30.0);

    // A bar no bounding box can reach filters every candidate out of the scan.
    gradient_match_options impossible;
    impossible.edge_count_threshold = 1000;
    gradient_matcher none(impossible);
    none.set_template(model);
    require(none.match(source).empty(),
            "An unreachable edge count threshold must reject every candidate");

    // Out-of-range thresholds are refused up front.
    gradient_match_options too_high;
    too_high.edge_count_threshold = 1000001;
    require_throws<std::invalid_argument>([&] { gradient_matcher rejected(too_high); });
}

// The object is placed hard against each corner so refine()'s candidate
// regions reach the map border. A Sobel window reads one pixel either side, so
// lazy_gradients() must clamp to width - 2 / height - 2 exactly as gradients()
// does. Clamping to width - 1 instead let value(1, 0) read input.pixels[width]
// -- one past the end, which Debug's checked operator[] rejects with a dialog
// while Release silently reads neighbouring heap. Regions never reached the
// border in the other tests, so only a placement like this exposes it.

// direct_refine hops the coarse scan's candidates straight to the finest level
// instead of refining one level at a time. It has to find the same object, and
// the point of the option is that one hop is cheaper than pyramid_levels - 1 of
// them, so time both. The object sits at angle 0 so the +/-15 degree window
// holds it and both modes search the same angles.
void test_direct_refine()
{
    const auto model = pattern();
    const auto placed = scene(model, 48.0, 44.0, 0.0);

    gradient_match_options options;
    options.pyramid_levels = 3;
    options.rotation_min_degrees = -15.0;
    options.rotation_max_degrees = 15.0;
    options.rotation_step_degrees = 1.0;
    options.candidate_count = 64;

    gradient_match_options direct_options = options;
    direct_options.direct_refine = true;

    const auto ms = [](auto since) {
        return std::chrono::duration<double, std::milli>(since).count();
    };

    double progressive_total = 0.0, direct_total = 0.0;
    double progressive_angle = 0.0, direct_angle = 0.0;

    // The first run warms the page cache and the rotation cache; time the rest.
    for (int run = 0; run < 21; ++run)
    {
        gradient_matcher progressive(options);
        progressive.set_template(model);
        const auto t0 = std::chrono::steady_clock::now();
        const auto r1 = best_of(progressive.match(placed));
        const auto elapsed0 = ms(std::chrono::steady_clock::now() - t0);
        if (run > 0) { progressive_total += elapsed0; progressive_angle = r1.angle_degrees; }
        check_location(r1, 48.0, 44.0, 0.0);

        gradient_matcher direct_matcher(direct_options);
        direct_matcher.set_template(model);
        const auto t1 = std::chrono::steady_clock::now();
        const auto r2 = best_of(direct_matcher.match(placed));
        const auto elapsed1 = ms(std::chrono::steady_clock::now() - t1);
        if (run > 0) { direct_total += elapsed1; direct_angle = r2.angle_degrees; }
        check_location(r2, 48.0, 44.0, 0.0);
    }

    std::cout << "direct_refine off: " << (progressive_total / 20.0) << " ms (angle "
              << progressive_angle << ")\n";
    std::cout << "direct_refine on : " << (direct_total / 20.0) << " ms (angle "
              << direct_angle << ")\n";
    if (direct_total > 0.0 && direct_total < progressive_total)
        std::cout << "direct_refine is " << (progressive_total / direct_total) << "x faster\n";
}

// save()/load() have to round-trip everything set_template() computed: a loaded
// matcher must match identically without re-running set_template(), keep the
// options it was saved with, and refuse a bad file without touching its own
// state. The temp file lands in the working directory (the build output dir).
void test_serialisation()
{
    const auto path = std::string("vf_serialisation_test.bin");

    gradient_match_options saved_options;
    saved_options.pyramid_levels = 3;
    saved_options.rotation_min_degrees = -45.0;
    saved_options.rotation_max_degrees = 45.0;
    saved_options.rotation_step_degrees = 5.0;
    saved_options.minimum_score = 0.65;
    saved_options.candidate_count = 24;
    saved_options.direct_refine = true;

    const auto model = pattern();
    const auto placed = scene(model, 54.0, 49.0, 30.0);

    gradient_matcher original(saved_options);
    original.set_template(model);
    const auto expected = best_of(original.match(placed));
    const auto expected_corners = original.rotated_template_corners();
    original.save(path);

    // A default-constructed matcher carries none of the saved settings, so the
    // loaded options can only come from the file.
    gradient_matcher restored;
    require(!restored.has_template(), "Fresh matcher unexpectedly has a template");
    restored.load(path);
    require(restored.has_template(), "Template not restored");
    const auto got = restored.options();
    require(got.pyramid_levels == saved_options.pyramid_levels, "pyramid_levels not restored");
    require(got.candidate_count == saved_options.candidate_count, "candidate_count not restored");
    require(got.direct_refine == saved_options.direct_refine, "direct_refine not restored");
    require(got.rotation_min_degrees == saved_options.rotation_min_degrees,
            "rotation_min not restored");
    require(got.minimum_score == saved_options.minimum_score, "minimum_score not restored");

    const auto actual = best_of(restored.match(placed));
    require(actual.found == expected.found, "found flag differs after load");
    require(actual.score == expected.score, "score differs after load");
    require(actual.x == expected.x && actual.y == expected.y,
            "centre differs after load");
    require(actual.angle_degrees == expected.angle_degrees, "angle differs after load");
    const auto actual_corners = restored.rotated_template_corners();
    require(actual_corners.size() == expected_corners.size(), "corner count differs after load");
    for (std::size_t i = 0; i < actual_corners.size(); ++i)
        require(std::memcmp(&actual_corners[i], &expected_corners[i],
                            sizeof(gradient_rotation_corners)) == 0,
                "rotation corners differ after load");
    std::cout << "serialisation round trip: score=" << actual.score << " center="
              << actual.x << "," << actual.y << " angle="
              << actual.angle_degrees << " levels=" << got.pyramid_levels
              << " angles=" << actual_corners.size() << "\n";

    // Saving with no template is a caller mistake, not a file problem.
    gradient_matcher empty;
    bool threw = false;
    try { empty.save(path); } catch (const std::logic_error&) { threw = true; }
    require(threw, "save() without a template did not throw");

    // Every bad-file case has to throw and leave the loaded state alone.
    const auto check_rejected = [&](const std::string& what) {
        std::ofstream blob(what, std::ios::binary | std::ios::trunc);
        blob << "this is not a matcher file at all, just plain text padding";
        blob.close();
        threw = false;
        try { restored.load(what); } catch (const std::runtime_error&) { threw = true; }
        require(threw, "load() accepted a non-matcher file");
        require(restored.has_template(), "Rejected load cleared the template");
        const auto after = best_of(restored.match(placed));
        require(after.score == expected.score && after.x == expected.x,
                "Rejected load disturbed the matcher state");
        std::remove(what.c_str());
    };
    check_rejected("vf_serialisation_garbage.bin");

    // Truncated: valid header, body cut short.
    {
        std::ifstream in(path, std::ios::binary);
        const std::vector<char> bytes((std::istreambuf_iterator<char>(in)),
                                       std::istreambuf_iterator<char>());
        in.close();
        const auto cut = std::string("vf_serialisation_cut.bin");
        std::ofstream out(cut, std::ios::binary | std::ios::trunc);
        out.write(bytes.data(), static_cast<std::streamsize>(bytes.size() / 2));
        out.close();
        threw = false;
        try { restored.load(cut); } catch (const std::runtime_error&) { threw = true; }
        require(threw, "load() accepted a truncated file");
        std::remove(cut.c_str());
    }

    threw = false;
    try { restored.load("vf_serialisation_missing.bin"); }
    catch (const std::runtime_error&) { threw = true; }
    require(threw, "load() of a missing file did not throw");

    {
        std::ifstream in(path, std::ios::binary | std::ios::ate);
        std::cout << "matcher file: " << path << " = " << in.tellg() << " bytes\n";
    }
    std::remove(path.c_str());
}

// Four objects in one frame: match() has to return them all rather than only
// the best one, and non-maximum suppression has to fold each object's
// duplicate detections down to a single hit. The angle half of the rule is
// what keeps a differently turned shape in the same place separate -- take it
// away and everything collapses into the single best hit.
void test_multi_object()
{
    const auto model = pattern();
    struct placement { double cx; double cy; double angle; };
    const placement objects[] = {{24.0, 24.0, 0.0}, {72.0, 24.0, 45.0},
                                 {24.0, 64.0, -30.0}, {72.0, 64.0, 90.0}};

    image board(96, 88, 1);
    for (const auto& object : objects)
    {
        const auto piece = scene(model, object.cx, object.cy, object.angle);
        for (std::size_t i = 0; i < board.stride() * board.height(); ++i)
            board.data()[i] = (std::max)(board.data()[i], piece.data()[i]);
    }

    gradient_match_options options;  // max_matches 8, radius = half diagonal, 30 degrees
    const double radius = std::hypot(model.width() / 2.0, model.height() / 2.0);
    gradient_matcher matcher(options);
    matcher.set_template(model);
    const auto found = matcher.match(board);
    std::cout << "multi object: returned " << found.size() << " of 4" << '\n';
    require(found.size() == 4, "All four objects must be returned");

    // each object in the scene has a matching result
    for (const auto& object : objects)
    {
        bool hit = false;
        for (const auto& match : found)
        {
            const double apart = std::abs(match.angle_degrees - object.angle);
            const double wrapped = apart > 180.0 ? 360.0 - apart : apart;
            if (std::hypot(match.x - object.cx, match.y - object.cy) <= 2.0
                && wrapped <= 5.0)
                hit = true;
        }
        require(hit, "An object in the scene was not returned");
    }

    // best score first, and no result is another result seen twice
    for (std::size_t i = 0; i < found.size(); ++i)
    {
        if (i > 0)
            require(found[i - 1].score >= found[i].score, "Results must be best first");
        for (std::size_t j = i + 1; j < found.size(); ++j)
        {
            const double apart = std::abs(found[i].angle_degrees - found[j].angle_degrees);
            const double wrapped = apart > 180.0 ? 360.0 - apart : apart;
            require(std::hypot(found[i].x - found[j].x, found[i].y - found[j].y) > radius
                    || wrapped > options.nms_angle_degrees,
                    "Two returned results are the same object twice");
        }
    }

    // Suppress on position alone, whatever the angle: a frame-wide radius plus
    // a full circle threshold leaves only the single best hit.
    gradient_match_options collapsed_options = options;
    collapsed_options.nms_radius = 4096;
    collapsed_options.nms_angle_degrees = 360.0;
    gradient_matcher collapsed_matcher(collapsed_options);
    collapsed_matcher.set_template(model);
    const auto collapsed = collapsed_matcher.match(board);
    std::cout << "multi object: angle-blind suppression -> " << collapsed.size() << '\n';
    require(collapsed.size() == 1, "Position-only suppression must leave one hit");

    // Now let the angle decide: only an exact angle match may suppress, so the
    // four differently turned objects survive a radius that covers the frame.
    gradient_match_options angle_options = options;
    angle_options.nms_radius = 4096;
    angle_options.nms_angle_degrees = 0.0;
    gradient_matcher angle_matcher(angle_options);
    angle_matcher.set_template(model);
    const auto kept = angle_matcher.match(board);
    std::cout << "multi object: angle-only suppression -> " << kept.size() << '\n';
    require(kept.size() >= 4, "A zero angle threshold must not merge different turns");
}
void test_border_object()
{
    const auto model = pattern();
    gradient_matcher matcher;
    matcher.set_template(model);
    const struct
    {
        double cx;
        double cy;
        const char* where;
    } placements[] = {
        {14.0, 13.0, "top-left"},
        {82.0, 13.0, "top-right"},
        {14.0, 75.0, "bottom-left"},
        {82.0, 75.0, "bottom-right"},
    };
    for (const auto& placement : placements)
    {
        std::cout << "border " << placement.where << ": ";
        const auto result = matcher.match(scene(model, placement.cx, placement.cy, 0.0));
        check_location(result, placement.cx, placement.cy, 0.0);
    }
}

void test_chamfer()
{
    const auto model = pattern();
    chamfer_matcher matcher;
    matcher.set_template(model);
    require(matcher.has_template(), "Chamfer template must register");
    require(!matcher.rotated_template_corners().empty(), "Chamfer rotation cache must exist");

    // 0 degrees: position and score from the distance field.
    {
        const auto matches = matcher.match(scene(model, 40.0, 30.0, 0.0));
        require(!matches.empty(), "Chamfer must find the pattern at 0 degrees");
        require(std::hypot(matches[0].x - 40.0, matches[0].y - 30.0) <= 2.0,
                "Chamfer position is off at 0 degrees");
        require(matches[0].score >= 0.7 && matches[0].score <= 1.0,
                "Chamfer score out of range");
        std::cout << "chamfer 0deg: center=" << matches[0].x << ',' << matches[0].y
                  << " score=" << matches[0].score << '\n';
    }

    // Rotated placement: the rotation cache and angle search must agree with
    // the scene's clockwise-positive convention.
    {
        const auto matches = matcher.match(scene(model, 60.0, 50.0, 30.0));
        require(!matches.empty(), "Chamfer must find the rotated pattern");
        require(std::hypot(matches[0].x - 60.0, matches[0].y - 50.0) <= 2.0,
                "Chamfer position is off for the rotated pattern");
        require(std::abs(matches[0].angle_degrees - 30.0)
                    <= matcher.options().rotation_step_degrees + 1e-9,
                "Chamfer angle is off for the rotated pattern");
        std::cout << "chamfer 30deg: center=" << matches[0].x << ',' << matches[0].y
                  << " angle=" << matches[0].angle_degrees
                  << " score=" << matches[0].score << '\n';
    }

    // A source with no edges has nothing to measure against.
    image blank(64, 64, 1);
    require(matcher.match(blank).empty(), "Chamfer must return nothing on an edgeless source");

    // No template is a logic error, invalid options fail at construction.
    require_throws<std::logic_error>([&] {
        chamfer_matcher empty;
        (void)empty.match(scene(model, 10.0, 10.0, 0.0));
    });
    require_throws<std::invalid_argument>([&] {
        chamfer_match_options bad;
        bad.minimum_score = 0.0;
        chamfer_matcher invalid(bad);
    });
    std::cout << "chamfer: all checks passed\n";
}

void test_chamfer_crop_border()
{
    // 검은 700^2 위 흰 L자(회전 비대칭 — 정사각형은 180° 짝이 동점이 되어
    // 자세 검증이 흐려진다). 크롭 경계는 흰 영역(전경)을 가로지르는데 그
    // '자른 줄'은 소스에 없는 유령 엣지다 — 구버전은 경계 전경을 윤곽으로
    // 세워 ceiling 거리(4px)가 점수를 ~0.82까지 떨어뜨렸다(기본 임계 0.7에서
    // 후보가 부실해지는 재현 수단이기도 하다).
    image scene(700, 700, 1);
    auto put = [&](int x, int y)
    {
        scene.data()[static_cast<std::size_t>(y) * scene.stride() + x] = 255;
    };
    for (int y = 100; y < 200; ++y)          // 가로 막대
        for (int x = 100; x < 450; ++x) put(x, y);
    for (int y = 100; y < 450; ++y)          // 세로 막대
        for (int x = 100; x < 200; ++x) put(x, y);
    const auto template_image = scene.crop(60, 60, 200, 200);

    chamfer_matcher matcher;   // 기본 옵션: minimum_score 0.7, ceiling 4
    matcher.set_template(template_image);
    const auto matches = matcher.match(scene);
    require(!matches.empty(), "cropped chamfer template must match at default threshold");
    const double score = matches[0].score;
    std::cout << "chamfer crop-border: center=" << matches[0].x << ',' << matches[0].y
              << " angle=" << matches[0].angle_degrees << " score=" << score << '\n';
    require(score >= 0.9, "crop-border phantom edges must not depress the score");
    require(std::hypot(matches[0].x - 159.5, matches[0].y - 159.5) <= 2.0,
            "cropped chamfer template must land on its true pose");
}

int main()
{
#ifdef _MSC_VER
    // Debug's checked STL paths report through a modal dialog by default, so a
    // failure leaves the test sitting on a click instead of exiting. Send those
    // reports to stderr so the run fails loudly and cleanly on every platform
    // the suite is expected to pass on.
    _CrtSetReportMode(_CRT_ASSERT, _CRTDBG_MODE_FILE);
    _CrtSetReportFile(_CRT_ASSERT, _CRTDBG_FILE_STDERR);
    _CrtSetReportMode(_CRT_ERROR, _CRTDBG_MODE_FILE);
    _CrtSetReportFile(_CRT_ERROR, _CRTDBG_FILE_STDERR);
#endif
    // Unbuffered, so a hard abort inside a checked path still shows which test
    // was running instead of losing the buffered lines.
    std::cout << std::unitbuf;
    static_assert(std::is_nothrow_move_constructible_v<visionforge::v1::shape_matching::gradient_matcher>);
    static_assert(std::is_standard_layout_v<visionforge::v1::shape_matching::gradient_match_result>);
    try { test_matching(); test_result_corners(); test_rotation_corners();
          test_full_rotation_range(); test_refine_options(); test_edge_count_threshold();
          test_border_object();
          test_direct_refine();
          test_multi_object();
          test_serialisation();
          test_validation();
          test_chamfer();
          test_chamfer_crop_border();
    }
    catch (const std::exception& error)
    {
        std::cerr << error.what() << '\n';
        return 1;
    }
    return 0;
}
