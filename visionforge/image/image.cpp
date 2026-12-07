#include "image.hpp"

#include <algorithm>
#include <cmath>
#include <limits>
#include <stdexcept>
#include <vector>

namespace visionforge::v1
{
namespace
{
std::size_t checked_multiply(std::size_t a, std::size_t b)
{
    if (b != 0 && a > (std::numeric_limits<std::size_t>::max)() / b)
    {
        throw std::length_error("Image size overflow");
    }

    return a * b;
}

std::size_t bytes_per_channel(pixel_type type)
{
    return type == pixel_type::float32 ? 4 : 1;
}
}

struct image::impl
{
    std::size_t width;
    std::size_t height;
    std::size_t channel;
    // stride 보다 먼저 선언돼야 초기화 순서(선언 순서)와 일치한다.
    pixel_type type;
    std::size_t stride;
    std::vector<std::uint8_t> pixels;

    impl(std::size_t w, std::size_t h, std::size_t c, pixel_type t)
        : width(w),
          height(h),
          channel(c),
          type(t),
          stride(checked_multiply(checked_multiply(w, c), bytes_per_channel(t))),
          pixels(checked_multiply(stride, h), 0)
    {
    }
};

image::image() noexcept = default;

image::image(std::size_t width, std::size_t height, std::size_t channel,
             pixel_type type)
{
    if (width == 0 || height == 0 || channel == 0)
    {
        throw std::invalid_argument(
            "Width, height and channel must be greater than zero");
    }

    impl_ = std::make_unique<impl>(width, height, channel, type);
}

image::~image() noexcept = default;

image::image(const image& other)
    : impl_(other.impl_ ? std::make_unique<impl>(*other.impl_) : nullptr)
{
}

image& image::operator=(const image& other)
{
    if (this != &other)
    {
        auto copied = other.impl_
                          ? std::make_unique<impl>(*other.impl_)
                          : nullptr;
        impl_.swap(copied);
    }

    return *this;
}

image::image(image&& other) noexcept = default;
image& image::operator=(image&& other) noexcept = default;

std::size_t image::width() const noexcept
{
    return impl_ ? impl_->width : 0;
}

std::size_t image::height() const noexcept
{
    return impl_ ? impl_->height : 0;
}

std::size_t image::channel() const noexcept
{
    return impl_ ? impl_->channel : 0;
}

std::size_t image::stride() const noexcept
{
    return impl_ ? impl_->stride : 0;
}

pixel_type image::type() const noexcept
{
    return impl_ ? impl_->type : pixel_type::uint8;
}

float* image::data_f32()
{
    if (!impl_ || impl_->type != pixel_type::float32)
        throw std::logic_error("data_f32() requires a float32 image");

    return reinterpret_cast<float*>(impl_->pixels.data());
}

const float* image::data_f32() const
{
    if (!impl_ || impl_->type != pixel_type::float32)
        throw std::logic_error("data_f32() requires a float32 image");

    return reinterpret_cast<const float*>(impl_->pixels.data());
}

std::uint8_t* image::data() noexcept
{
    return impl_ ? impl_->pixels.data() : nullptr;
}

const std::uint8_t* image::data() const noexcept
{
    return impl_ ? impl_->pixels.data() : nullptr;
}

image image::resize(std::size_t width, std::size_t height,
                    resize_interpolation interpolation) const
{
    if (!impl_)
        throw std::logic_error("Cannot resize an empty image");
    if (width == 0 || height == 0)
        throw std::invalid_argument("Resize dimensions must be greater than zero");
    if (interpolation != resize_interpolation::nearest
        && interpolation != resize_interpolation::bilinear)
        throw std::invalid_argument("Unknown resize interpolation");
    if (width == impl_->width && height == impl_->height)
        return *this;

    image result(width, height, impl_->channel, impl_->type);
    const double scale_x = static_cast<double>(impl_->width) / static_cast<double>(width);
    const double scale_y = static_cast<double>(impl_->height) / static_cast<double>(height);
    const auto* source = data();
    auto* destination = result.data();
    const auto channels = channel();
    // 픽셀 단위 오프셋이 아니라 바이트 단위 — float32 에서는 채널당 4바이트다.
    const auto pixel_bytes = channels * bytes_per_channel(impl_->type);
    for (std::size_t y = 0; y < height; ++y)
    {
        for (std::size_t x = 0; x < width; ++x)
        {
            const auto output = y * result.stride() + x * pixel_bytes;
            if (interpolation == resize_interpolation::nearest)
            {
                const auto sx = (std::min)(static_cast<std::size_t>((static_cast<double>(x) + 0.5) * scale_x), impl_->width - 1);
                const auto sy = (std::min)(static_cast<std::size_t>((static_cast<double>(y) + 0.5) * scale_y), impl_->height - 1);
                std::copy_n(source + sy * stride() + sx * pixel_bytes, pixel_bytes, destination + output);
                continue;
            }

            const double sx = std::clamp((static_cast<double>(x) + 0.5) * scale_x - 0.5,
                                         0.0, static_cast<double>(impl_->width - 1));
            const double sy = std::clamp((static_cast<double>(y) + 0.5) * scale_y - 0.5,
                                         0.0, static_cast<double>(impl_->height - 1));
            const auto x0 = static_cast<std::size_t>(sx), y0 = static_cast<std::size_t>(sy);
            const auto x1 = (std::min)(x0 + 1, impl_->width - 1);
            const auto y1 = (std::min)(y0 + 1, impl_->height - 1);
            const double fx = sx - static_cast<double>(x0), fy = sy - static_cast<double>(y0);
            if (impl_->type == pixel_type::float32)
            {
                // float 는 0~255 로 재기하지 않는다 — 원본 범위를 그대로 섞는다.
                const auto* floats = reinterpret_cast<const float*>(source);
                auto* target = reinterpret_cast<float*>(destination);
                const auto source_row = stride() / sizeof(float);
                const auto target_row = result.stride() / sizeof(float);
                const auto target_at = y * target_row + x * channels;
                for (std::size_t c = 0; c < channels; ++c)
                {
                    const double top = (1.0 - fx) * floats[y0 * source_row + x0 * channels + c]
                                     + fx * floats[y0 * source_row + x1 * channels + c];
                    const double bottom = (1.0 - fx) * floats[y1 * source_row + x0 * channels + c]
                                        + fx * floats[y1 * source_row + x1 * channels + c];
                    target[target_at + c] = static_cast<float>((1.0 - fy) * top + fy * bottom);
                }
                continue;
            }
            for (std::size_t c = 0; c < channels; ++c)
            {
                const double top = (1.0 - fx) * source[y0 * stride() + x0 * channels + c]
                                 + fx * source[y0 * stride() + x1 * channels + c];
                const double bottom = (1.0 - fx) * source[y1 * stride() + x0 * channels + c]
                                    + fx * source[y1 * stride() + x1 * channels + c];
                const double value = (1.0 - fy) * top + fy * bottom;
                destination[output + c] = static_cast<std::uint8_t>(std::clamp(std::lround(value), 0L, 255L));
            }
        }
    }
    return result;
}

image image::crop(std::size_t x, std::size_t y, std::size_t width, std::size_t height) const
{
    if (!impl_)
        throw std::logic_error("Cannot crop an empty image");
    if (width == 0 || height == 0)
        throw std::invalid_argument("Crop dimensions must be greater than zero");
    // Subtract after testing the origin so oversized unsigned arguments cannot wrap.
    if (x >= impl_->width || y >= impl_->height
        || width > impl_->width - x || height > impl_->height - y)
        throw std::out_of_range("Crop rectangle is outside the image");
    image result(width, height, channel(), impl_->type);
    const auto pixel_bytes = channel() * bytes_per_channel(impl_->type);
    for (std::size_t row = 0; row < height; ++row)
        std::copy_n(data() + (y + row) * stride() + x * pixel_bytes,
                    result.stride(), result.data() + row * result.stride());
    return result;
}
}

// v1 뒤에 붙는 유틸리티 네임스페이스.
namespace visionforge::utils
{
namespace
{
// 1차 유클리드 거리 변환: d[q] = min_p ( f[p] + (q - p)^2 ).
// 파라볼라 하강선 낙하법(Felzenszwalb-Huttenlocher)으로 O(n)에 정확하다.
//
// f[p] 는 그 위치의 제곱거리 후보 — 피처면 0, 비피처면 huge 다. 수식을
// (f[q] - f[p]) + (q^2 - p^2) 로 배치한 건 huge - huge = NaN 을 피하기 위해서
// 두 값이 같으면 뺄셈이 정확히 0 이 되어 남은 항만으로 정확히 나온다.
void transform_1d(const double* f, double* d, std::size_t n,
                  std::size_t* envelope, double* boundary)
{
    constexpr double infinity = std::numeric_limits<double>::infinity();
    std::size_t k = 0;
    envelope[0] = 0;
    boundary[0] = -infinity;
    boundary[1] = infinity;
    for (std::size_t q = 1; q < n; ++q)
    {
        const double q_squared = static_cast<double>(q) * q;
        double s = ((f[q] - f[envelope[k]])
                    + (q_squared
                       - static_cast<double>(envelope[k]) * envelope[k]))
                   / (2.0 * static_cast<double>(q - envelope[k]));
        // boundary[0] 이 -infinity 라 k 는 0 에서 멈춘다.
        while (s <= boundary[k])
        {
            --k;
            s = ((f[q] - f[envelope[k]])
                 + (q_squared
                    - static_cast<double>(envelope[k]) * envelope[k]))
                / (2.0 * static_cast<double>(q - envelope[k]));
        }
        ++k;
        envelope[k] = q;
        boundary[k] = s;
        boundary[k + 1] = infinity;
    }
    k = 0;
    for (std::size_t q = 0; q < n; ++q)
    {
        while (boundary[k + 1] < static_cast<double>(q))
            ++k;
        const double delta =
            static_cast<double>(q) - static_cast<double>(envelope[k]);
        d[q] = delta * delta + f[envelope[k]];
    }
}
}

v1::image distance_image(const v1::image& source)
{
    const std::size_t width = source.width();
    const std::size_t height = source.height();
    if (width == 0 || height == 0 || source.data() == nullptr)
        return v1::image();     // 빈 입력 → 빈 이미지

    constexpr double huge = 1e18;
    std::vector<double> grid(width * height, huge);
    const auto channels = source.channel();
    const auto* pixels = source.data();
    const auto stride = source.stride();
    bool has_feature = false;
    for (std::size_t y = 0; y < height; ++y)
    {
        for (std::size_t x = 0; x < width; ++x)
        {
            const auto* row = pixels + y * stride + x * channels;
            bool feature = false;
            for (std::size_t c = 0; c < channels && !feature; ++c)
                feature = row[c] != 0;
            if (feature)
            {
                grid[y * width + x] = 0.0;
                has_feature = true;
            }
        }
    }

    v1::image result(width, height, 1, v1::pixel_type::float32);
    auto* output = result.data_f32();
    if (!has_feature)
    {
        // 피처가 없으면 거리는 무한대 — 정의상 그렇다.
        std::fill(output, output + width * height,
                  std::numeric_limits<float>::infinity());
        return result;
    }

    std::vector<double> column(height), column_done(height);
    std::vector<std::size_t> column_envelope(height);
    std::vector<double> column_boundary(height + 1);
    for (std::size_t x = 0; x < width; ++x)
    {
        for (std::size_t y = 0; y < height; ++y)
            column[y] = grid[y * width + x];
        transform_1d(column.data(), column_done.data(), height,
                     column_envelope.data(), column_boundary.data());
        for (std::size_t y = 0; y < height; ++y)
            grid[y * width + x] = column_done[y];
    }

    std::vector<double> row_done(width);
    std::vector<std::size_t> row_envelope(width);
    std::vector<double> row_boundary(width + 1);
    for (std::size_t y = 0; y < height; ++y)
    {
        transform_1d(grid.data() + y * width, row_done.data(), width,
                     row_envelope.data(), row_boundary.data());
        for (std::size_t x = 0; x < width; ++x)
            output[y * width + x] =
                static_cast<float>(std::sqrt(row_done[x]));
    }
    return result;
}
}
