#pragma once

#include "shape_matching_export.hpp"
#include "image.hpp"

#include <cstddef>
#include <memory>
#include <string>
#include <vector>

namespace visionforge::v1::shape_matching
{
// chamfer matching — the shape matching family's distance-transform member.
// The template is a set of edge points; the source becomes a distance field
// (visionforge::utils::distance_image) giving every pixel its distance to the
// nearest source edge. A pose scores by how far the transformed template
// points land from source edges: mean distance, normalised by
// maximum_distance into a 0..1 similarity where higher is better, so the
// result table, minimum_score, NMS and max_matches behave exactly as they do
// for gradient_matcher.
struct chamfer_match_options
{
    // Search pyramid over the distance field. The field downsamples safely
    // (unlike thin edges), so the coarsest level scans a small map and the
    // candidate neighbourhoods narrow toward the original resolution.
    // 1 scans the original distance field directly. Includes the original.
    std::size_t pyramid_levels = 3;
    double rotation_min_degrees = -180.0;
    double rotation_max_degrees = 180.0;
    double rotation_step_degrees = 5.0;
    // Chamfer scores pass threshold at minimum_score, same scale as gradient matching.
    double minimum_score = 0.7;
    // Normalisation ceiling in source pixels: a mean template-point distance of
    // maximum_distance scores 0, a perfect fit scores 1. Keep it near the edge
    // tolerance you expect (a few pixels); raising it widens the useful score
    // range but flattens differences between good and bad poses.
    double maximum_distance = 4.0;
    // Binarisation for extracting edges from template and source alike.
    // 0 runs Otsu's method per image, 1..255 fixes the threshold.
    double edge_threshold = 0.0;
    // Template edge points are decimated evenly to at most this many before
    // registration. Points are the per-pose cost, so this is the strongest
    // speed lever; too low and thin details drop out of the model.
    std::size_t maximum_points = 1024;
    // The coarse scan scores with at most this many points (the full set is
    // used for refinement and the final score). Cheap early discrimination
    // only — it never decides the reported score.
    std::size_t scan_points = 128;
    // Slide the coarsest scan across the map every N pixels. Positions drop by
    // about step^2. The gap floor(step / 2) must stay within
    // refine_position_radius so a match between grid points is recoverable;
    // validate_options rejects larger steps.
    std::size_t search_step = 1;
    // Coarse scan takes every N-th rotation; refine_angle_steps must cover
    // floor(N / 2) steps or validate_options rejects the pair.
    std::size_t angle_scan_step = 1;
    // How many coarse candidates survive to refinement, highest scan score first.
    std::size_t candidate_count = 32;
    // Per-level refinement window around each candidate: position radius in
    // pixels and rotation steps, checked at every pyramid level down to the
    // original resolution. Cost per candidate is (2*radius+1)^2 * (2*steps+1)
    // scores. 0 refines in place (fastest, least accurate).
    std::size_t refine_position_radius = 2;
    std::size_t refine_angle_steps = 1;
    // How many objects match() may return, highest score first. Every result
    // passes minimum_score and non-maximum suppression.
    std::size_t max_matches = 8;
    // Same suppression contract as gradient_matcher: a candidate within
    // nms_radius of a kept result and within nms_angle_degrees of its rotation
    // is a duplicate. 0 computes the radius as half the template diagonal.
    std::size_t nms_radius = 0;
    double nms_angle_degrees = 30.0;
    // Position-only suppression: within position_nms_radius of a kept,
    // higher-scored result, drop regardless of angle (see gradient options).
    bool position_nms = false;
    std::size_t position_nms_radius = 32;
};

struct chamfer_match_point
{
    double x = 0.0;
    double y = 0.0;
};

struct chamfer_match_result
{
    bool found = false;
    // Template center in original source-image pixels; valid when found is true.
    double x = 0.0;
    double y = 0.0;
    // Positive angles rotate clockwise in image coordinates.
    double angle_degrees = 0.0;
    // 0..1 similarity: 1 - mean_point_distance / maximum_distance.
    double score = 0.0;
    // Rotated template corners in original source-image pixels; valid when found.
    // Names refer to the unrotated template corners, bounds use pixel centers,
    // draw: top_left, top_right, bottom_right, bottom_left, top_left.
    chamfer_match_point top_left;
    chamfer_match_point top_right;
    chamfer_match_point bottom_left;
    chamfer_match_point bottom_right;
};

// The template's own corner box at one rotation angle, relative to the
// template center. Add a result's x/y to place it on an image.
struct chamfer_rotation_corners
{
    double angle_degrees = 0.0;
    chamfer_match_point top_left;
    chamfer_match_point top_right;
    chamfer_match_point bottom_left;
    chamfer_match_point bottom_right;
};

class chamfer_matcher
{
public:
    using shared_chamfer_matcher = std::shared_ptr<chamfer_matcher>;
    using shared_const_chamfer_matcher = std::shared_ptr<const chamfer_matcher>;
    using unique_chamfer_matcher = std::unique_ptr<chamfer_matcher>;

    visionforge_shape_api explicit chamfer_matcher(const chamfer_match_options& options = {});
    visionforge_shape_api ~chamfer_matcher() noexcept;
    visionforge_shape_api chamfer_matcher(const chamfer_matcher& other);
    visionforge_shape_api chamfer_matcher& operator=(const chamfer_matcher& other);
    visionforge_shape_api chamfer_matcher(chamfer_matcher&& other) noexcept;
    visionforge_shape_api chamfer_matcher& operator=(chamfer_matcher&& other) noexcept;

    // Extracts edge points from the template and precomputes every rotation's
    // point set and corner box; does not retain the input image.
    visionforge_shape_api void set_template(const image& template_image);
    visionforge_shape_api void clear_template() noexcept;
    [[nodiscard]] visionforge_shape_api bool has_template() const noexcept;
    [[nodiscard]] visionforge_shape_api chamfer_match_options options() const noexcept;
    // Applies a new option bundle. When a template is set, values the cached
    // model depends on (pyramid level count, rotation set, point decimation)
    // are rejected; tune the rest in place.
    visionforge_shape_api void set_options(const chamfer_match_options& value);

    // Returns every distinct object found, best score first. Each result has
    // passed minimum_score and non-maximum suppression. Empty means nothing
    // matched (no source edges counts as nothing to match against).
    // Raises logic_error before a template is set and invalid_argument for a
    // bad source or options.
    [[nodiscard]] visionforge_shape_api std::vector<chamfer_match_result> match(const image& source) const;

    // One entry per configured rotation angle, corners relative to the
    // template center. Empty when no template is set.
    [[nodiscard]] visionforge_shape_api std::vector<chamfer_rotation_corners> rotated_template_corners() const;

private:
    struct impl;
    std::unique_ptr<impl> impl_;
};
}
