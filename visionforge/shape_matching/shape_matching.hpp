#pragma once

#include "shape_matching_export.hpp"
#include "image.hpp"

#include <cstddef>
#include <memory>
#include <string>
#include <vector>

namespace visionforge::v1::shape_matching
{
struct gradient_match_options
{
    // Includes the original image. One level searches the original image directly.
    // Every template level must be at least 5 x 5.
    std::size_t pyramid_levels = 3;
    double rotation_min_degrees = -180.0;
    double rotation_max_degrees = 180.0;
    double rotation_step_degrees = 5.0;
    double minimum_score = 0.7;
    double gradient_threshold = 8.0;
    std::size_t maximum_features = 512;
    std::size_t candidate_count = 32;
    // refine() searches each coarse candidate inside this neighborhood instead of
    // the whole level. Both are counts: radius in pixels, steps in rotation steps.
    // 0 refines at the coarse position/angle only. Cost per candidate is
    // (2 * radius + 1)^2 * (2 * steps + 1) scores.
    std::size_t refine_position_radius = 2;
    std::size_t refine_angle_steps = 1;
    // Summed-area prefilter on the first (coarsest) scan: a candidate whose
    // bounding box holds fewer edge pixels than this is dropped before scoring.
    // 0 keeps the base behaviour of dropping only boxes with no edge at all;
    // raise it to also drop boxes whose edges are too sparse to be worth scoring.
    // This trades recall for speed: too high and real matches get filtered out.
    std::size_t edge_count_threshold = 0;
    // Take the coarsest scan's candidates straight to the finest level in one
    // hop instead of refining one level at a time: pyramid_levels - 1 refine
    // stages become 1, so it is faster, but the coarse position error is never
    // narrowed in between. The match is less accurate for it, and the error a
    // coarse position carries is 2^(pyramid_levels - 1) finest-level pixels, so
    // raise refine_position_radius if matches start being missed.
    bool direct_refine = false;
    // How many objects match() may return, highest score first. Every result
    // passes minimum_score and non-maximum suppression. 1 gives the single-best
    // behaviour this function had when it returned one struct.
    std::size_t max_matches = 8;
    // Non-maximum suppression works on the centre: a candidate is dropped as a
    // duplicate of a kept result when it is within nms_radius pixels of it and
    // within nms_angle_degrees of its rotation. 0 computes the radius as half
    // the template's diagonal, so it scales with the template.
    // A candidate at the same place but a much wider angle is NOT suppressed:
    // the same spot can hold a shape turned differently, which is a separate
    // object, so only the angle decides that.
    std::size_t nms_radius = 0;
    double nms_angle_degrees = 30.0;
    // Position-only suppression over the kept results: a candidate whose centre
    // is within position_nms_radius of an already-kept, higher-scored result is
    // dropped no matter how far apart their angles are. The angle window above
    // deliberately keeps same-spot/different-rotation pairs, but a
    // near-symmetric template matched at 0° and 180° then draws two identical
    // boxes on one object, which reads as a duplicate. Position gets the final
    // word only when this is on; radius is its own threshold, in pixels.
    bool position_nms = false;
    std::size_t position_nms_radius = 32;
    // Slide the coarsest scan across the map every N pixels instead of every
    // pixel. Positions drop by about step^2, which is the single biggest lever
    // on full_search cost. A match sitting between two grid points is only
    // recoverable if refine_position_radius reaches it, so the gap
    // floor(step / 2) must stay within that radius -- validate_options
    // rejects larger steps. 1 is the exhaustive scan this had before.
    std::size_t search_step = 1;
    // Angle pyramid: full_scan takes every N-th rotation instead of all of
    // them, so the coarse pass costs 1/N as many scores. The rotations
    // themselves stay precomputed for every angle -- only the ones the scan
    // visits change. A candidate can then be up to floor(N/2) steps off the
    // true angle, so refine_angle_steps has to cover that gap;
    // validate_options rejects a combination that cannot. 1 scans every angle,
    // which is what this did before.
    std::size_t angle_scan_step = 1;
    // Worker threads for the angle-parallel parts of match(): full_search runs
    // one rotation per independent scan and refine runs one candidate per
    // independent neighbourhood, so both split cleanly. 0 resolves to
    // std::thread::hardware_concurrency(), capped at the number of units the
    // pass actually has -- more threads than angles or candidates only adds
    // scheduling. 1 is serial, which is what profiling forces anyway because
    // the counters are not synchronised.
    //
    // Measured scaling on 16 cores (217.7 ms serial, recommended config):
    // 2 threads 144.2, 4 106.2, 8 87.3, auto 77.3 ms -- 2.8x, with identical
    // results at every count. Set 1 when the calling thread must stay
    // responsive; the default takes every core the machine reports.
    std::size_t parallel_threads = 0;
};

// A rectangle in template-image coordinates. Features that fall inside a
// don't-care rectangle are dropped while the template is registered, so they
// never enter the model and never vote in score(). The coordinates are level
// 0 pixels; the filter scales them per pyramid level.
struct gradient_match_rect
{
    int x = 0;
    int y = 0;
    int width = 0;
    int height = 0;
};

struct gradient_match_point
{
    double x = 0.0;
    double y = 0.0;
};

struct gradient_match_result
{
    bool found = false;
    // Template center in original source-image pixels; valid when found is true.
    double x = 0.0;
    double y = 0.0;
    // Positive angles rotate clockwise in image coordinates.
    double angle_degrees = 0.0;
    double score = 0.0;
    // Rotated template corners in original source-image pixels; valid when found is true.
    // Names refer to the unrotated template corners, and follow its rotation.
    // Bounds use pixel centers: (0, 0) through (width - 1, height - 1).
    // Draw in order: top_left, top_right, bottom_right, bottom_left, top_left.
    gradient_match_point top_left;
    gradient_match_point top_right;
    gradient_match_point bottom_left;
    gradient_match_point bottom_right;
};

// The template's own corner box at one rotation angle, relative to the template
// center rather than any source image. Add a center (for example gradient_match_result::x/y)
// to place it on an image.
struct gradient_rotation_corners
{
    double angle_degrees = 0.0;
    // Names refer to the unrotated template corners, and follow its rotation.
    // Bounds use pixel centers: (0, 0) through (width - 1, height - 1).
    gradient_match_point top_left;
    gradient_match_point top_right;
    gradient_match_point bottom_left;
    gradient_match_point bottom_right;
};

class gradient_matcher
{
public:
    using shared_gradient_matcher = std::shared_ptr<gradient_matcher>;
    using shared_const_gradient_matcher = std::shared_ptr<const gradient_matcher>;
    using unique_gradient_matcher = std::unique_ptr<gradient_matcher>;

    visionforge_shape_api explicit gradient_matcher(const gradient_match_options& options = {});
    visionforge_shape_api ~gradient_matcher() noexcept;
    visionforge_shape_api gradient_matcher(const gradient_matcher& other);
    visionforge_shape_api gradient_matcher& operator=(const gradient_matcher& other);
    visionforge_shape_api gradient_matcher(gradient_matcher&& other) noexcept;
    visionforge_shape_api gradient_matcher& operator=(gradient_matcher&& other) noexcept;

    // Extracts and owns template features; does not retain the input image.
    // Precomputes every rotation's features and corner box once, so match() reuses them.
    visionforge_shape_api void set_template(const image& template_image);
    // Same, but every feature whose centre lands inside one of the rectangles
    // is discarded before the deterministic sampling, so the model holds only
    // the region you meant to register. Rectangles outside the template are
    // ignored; dropping everything leaves extract()'s four-feature minimum to
    // report it.
    visionforge_shape_api void set_template(const image& template_image,
                                            const std::vector<gradient_match_rect>& dont_care);
    visionforge_shape_api void clear_template() noexcept;
    [[nodiscard]] visionforge_shape_api bool has_template() const noexcept;
    [[nodiscard]] visionforge_shape_api gradient_match_options options() const noexcept;
    // Applies a new option bundle in place. load() deliberately replaces the
    // constructor's options with the file's (see load()), so a caller that wants
    // its own bundle back after restoring a template from a file needs this.
    // The template model is already built, so values that would disagree with it
    // (pyramid level count, rotation angle set) are rejected outright.
    visionforge_shape_api void set_options(const gradient_match_options& value);
    // Returns every distinct object found, best score first. Each result has
    // passed minimum_score and non-maximum suppression, so the same object
    // detected at several positions or angles appears once. Empty means nothing
    // matched. Raises logic_error before a template is set and invalid_argument
    // for a bad source or options.
    [[nodiscard]] visionforge_shape_api std::vector<gradient_match_result> match(const image& source) const;

    // One entry per configured rotation angle, in the order match() searches them.
    // Empty when no template is set. Corners are relative to the template center.
    [[nodiscard]] visionforge_shape_api std::vector<gradient_rotation_corners> rotated_template_corners() const;

    // Writes everything set_template() computed: the options, the per-level
    // template features and the whole rotation cache. A matcher restored by
    // load() matches straight away without re-running set_template().
    // The raw template image is deliberately not part of the file -- set_template()
    // keeps only the features it extracted, never the input pixels.
    // Throws std::logic_error when no template is set, std::runtime_error when
    // the file cannot be written.
    visionforge_shape_api void save(const std::string& path) const;

    // Reads what save() wrote and replaces this matcher's state with it, options
    // included, so options() reflects the loaded file rather than the constructor.
    // The file format is fixed width and little-endian, so a file written on x64
    // loads on x86 and the other way round.
    // Throws std::runtime_error when the file cannot be read, is not a matcher
    // file, has an unsupported version, or fails a consistency check. The
    // matcher's own state is untouched in every failure case -- the new state is
    // built first and swapped in only once it has passed every check.
    visionforge_shape_api void load(const std::string& path);

private:
    struct impl;
    std::unique_ptr<impl> impl_;
};
}
