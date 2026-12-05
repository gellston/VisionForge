#pragma once

#include "export.hpp"

#include <cstddef>
#include <cstdint>
#include <memory>

namespace visionforge::v1
{
enum class resize_interpolation
{
    nearest,
    bilinear
};

// 픽셀 저장 타입. uint8 이 기본이고 기존 모든 호출 지점은 그대로다:
// 기본 인자 덕분에 image(w, h, c) 는 여전히 8비트 이미지를 만든다.
enum class pixel_type
{
    uint8,     // 채널당 1바이트
    float32    // 채널당 4바이트 — 거리·깊이·확률처럼 255 를 넘는 값을 담는다
};

class image
{
public:
    using shared_image = std::shared_ptr<image>;
    using shared_const_image = std::shared_ptr<const image>;
    using unique_image = std::unique_ptr<image>;

    visionforge_api image() noexcept;
    visionforge_api image(std::size_t width, std::size_t height, std::size_t channel,
                          pixel_type type = pixel_type::uint8);
    visionforge_api ~image() noexcept;

    // Copies own independent pixel buffers.
    visionforge_api image(const image& other);
    visionforge_api image& operator=(const image& other);
    visionforge_api image(image&& other) noexcept;
    visionforge_api image& operator=(image&& other) noexcept;

    [[nodiscard]] visionforge_api std::size_t width() const noexcept;
    [[nodiscard]] visionforge_api std::size_t height() const noexcept;
    [[nodiscard]] visionforge_api std::size_t channel() const noexcept;
    [[nodiscard]] visionforge_api pixel_type type() const noexcept;

    // Number of bytes per row; channels are interleaved, one byte each.
    [[nodiscard]] visionforge_api std::size_t stride() const noexcept;

    // 픽셀 저장소를 가리키는 raw 포인터(타입 불문, 바이트 뷰).
    // Empty and moved-from images return nullptr.
    [[nodiscard]] visionforge_api std::uint8_t* data() noexcept;
    [[nodiscard]] visionforge_api const std::uint8_t* data() const noexcept;

    // float32 이미지의 값 뷰. 다른 타입이면 std::logic_error.
    [[nodiscard]] visionforge_api float* data_f32();
    [[nodiscard]] visionforge_api const float* data_f32() const;

    // Returns an independent image without modifying the source. Channels are unchanged.
    // Bilinear sampling uses pixel centers and replicated borders.
    [[nodiscard]] visionforge_api image resize(
        std::size_t width, std::size_t height,
        resize_interpolation interpolation = resize_interpolation::bilinear) const;

    // Copies [x, x + width) x [y, y + height); the rectangle must be inside the image.
    [[nodiscard]] visionforge_api image crop(
        std::size_t x, std::size_t y, std::size_t width, std::size_t height) const;

private:
    struct impl;
    std::unique_ptr<impl> impl_;
};
}

// v1 뒤에 붙는 유틸리티 네임스페이스 — 라이브러리의 순수 연산들.
namespace visionforge::utils
{
// 거리 이미지: 원본의 각 픽셀에 "가장 가까운 피처 픽셀까지의 유클리드 거리"를
// 담는 단일 채널 float32 이미지를 돌려준다. 피처 = 0 이 아닌 픽셀(엣지 맵에서
// 흰 픽셀)이며, 다채널이면 어느 채널이든 0 이 아니면 피처다. 거리는 소스
// 픽셀 단위이며 255 로 재기되지 않는다 — 1000 px 너비 이미지에서 400 px 떨어진
// 픽셀도 400 으로 나온다. 피처가 하나도 없으면 모든 값이 무한대다.
// (정확한 유클리드 거리 변환, O(하x너비).)
[[nodiscard]] visionforge_api v1::image distance_image(const v1::image& source);
}
