#include "image.hpp"

#include <cstddef>
#include <cstdint>
#include <cmath>
#include <exception>
#include <iostream>
#include <limits>
#include <memory>
#include <stdexcept>
#include <type_traits>
#include <utility>

namespace
{
using visionforge::v1::image;

static_assert(std::is_same_v<image::shared_image, std::shared_ptr<image>>);
static_assert(std::is_same_v<image::shared_const_image, std::shared_ptr<const image>>);
static_assert(std::is_same_v<image::unique_image, std::unique_ptr<image>>);
static_assert(std::is_same_v<decltype(std::declval<const image&>().data()),
                             const std::uint8_t*>);
static_assert(std::is_nothrow_move_constructible_v<image>);
static_assert(std::is_nothrow_move_assignable_v<image>);

// Release builds must run these checks too.
void require(bool condition)
{
    if (!condition)
        throw std::runtime_error("Image check failed");
}

void require_empty(const image& value)
{
    require(value.width() == 0 && value.height() == 0 && value.channel() == 0);
    require(value.stride() == 0 && value.data() == nullptr);
}

template <typename exception, typename action>
void require_throws(action&& operation)
{
    try { operation(); }
    catch (const exception&) { return; }
    throw std::runtime_error("Expected exception was not thrown");
}

void test_resize()
{
    using visionforge::v1::resize_interpolation;
    image original(2, 2, 1);
    original.data()[0] = 0;
    original.data()[1] = 100;
    original.data()[2] = 150;
    original.data()[3] = 250;
    const image& input = original;
    auto average = input.resize(1, 1);
    require(average.width() == 1 && average.height() == 1 && average.channel() == 1);
    require(average.data()[0] == 125);
    auto nearest = input.resize(4, 4, resize_interpolation::nearest);
    for (std::size_t y = 0; y < 4; ++y)
        for (std::size_t x = 0; x < 4; ++x)
            require(nearest.data()[y * nearest.stride() + x] == original.data()[(y / 2) * 2 + x / 2]);
    auto linear = input.resize(4, 4);
    require(linear.data()[0] == 0 && linear.data()[3] == 100);
    require(linear.data()[12] == 150 && linear.data()[15] == 250);
    require(linear.data()[5] == 63 && linear.data()[10] == 188);
    auto identity = input.resize(2, 2);
    require(identity.data() != original.data());
    identity.data()[0] = 255;
    require(original.data()[0] == 0 && original.width() == 2 && original.height() == 2);

    image color(2, 1, 3);
    for (std::size_t c = 0; c < 3; ++c)
    {
        color.data()[c] = static_cast<std::uint8_t>(c * 10);
        color.data()[3 + c] = static_cast<std::uint8_t>(100 + c * 10);
    }
    const auto mixed = color.resize(1, 1);
    require(mixed.channel() == 3 && mixed.stride() == 3);
    for (std::size_t c = 0; c < 3; ++c)
        require(mixed.data()[c] == 50 + c * 10);
    image single(1, 1, 4);
    const std::uint8_t channels[] = {255, 0, 128, 67};
    for (std::size_t c = 0; c < 4; ++c)
        single.data()[c] = channels[c];
    const auto expanded = single.resize(7, 3);
    for (std::size_t i = 0; i < expanded.stride() * expanded.height(); ++i)
        require(expanded.data()[i] == channels[i % 4]);

    require_throws<std::invalid_argument>([&] { (void)input.resize(0, 1); });
    require_throws<std::invalid_argument>([&] { (void)input.resize(1, 0); });
    require_throws<std::invalid_argument>([&] { (void)input.resize(2, 2, static_cast<resize_interpolation>(99)); });
    require_throws<std::length_error>([&] { (void)input.resize((std::numeric_limits<std::size_t>::max)(), 2); });
    require_throws<std::logic_error>([] { (void)image{}.resize(1, 1); });
}

void test_crop()
{
    image original(5, 4, 4);
    for (std::size_t y = 0; y < original.height(); ++y)
        for (std::size_t x = 0; x < original.width(); ++x)
            for (std::size_t c = 0; c < original.channel(); ++c)
                original.data()[y * original.stride() + x * 4 + c] = static_cast<std::uint8_t>(y * 40 + x * 5 + c);
    const image& input = original;
    auto cropped = input.crop(1, 1, 3, 2);
    require(cropped.width() == 3 && cropped.height() == 2 && cropped.channel() == 4 && cropped.stride() == 12);
    for (std::size_t y = 0; y < cropped.height(); ++y)
        for (std::size_t x = 0; x < cropped.width(); ++x)
            for (std::size_t c = 0; c < cropped.channel(); ++c)
                require(cropped.data()[y * cropped.stride() + x * 4 + c]
                        == original.data()[(y + 1) * original.stride() + (x + 1) * 4 + c]);
    cropped.data()[0] = 0;
    require(original.data()[original.stride() + 4] == 45);
    auto full = input.crop(0, 0, 5, 4);
    require(full.data() != original.data() && full.stride() == original.stride());
    const auto edge = input.crop(4, 3, 1, 1);
    require(edge.data()[0] == 140 && edge.data()[3] == 143);
    require_throws<std::out_of_range>([&] { (void)input.crop(5, 0, 1, 1); });
    require_throws<std::out_of_range>([&] { (void)input.crop(0, 4, 1, 1); });
    require_throws<std::out_of_range>([&] { (void)input.crop(4, 3, 2, 1); });
    require_throws<std::out_of_range>([&] { (void)input.crop(4, 3, 1, 2); });
    require_throws<std::out_of_range>([&] { (void)input.crop((std::numeric_limits<std::size_t>::max)(), 0, 2, 1); });
    require_throws<std::out_of_range>([&] { (void)input.crop(1, 1, (std::numeric_limits<std::size_t>::max)(), 1); });
    require_throws<std::invalid_argument>([&] { (void)input.crop(0, 0, 0, 1); });
    require_throws<std::invalid_argument>([&] { (void)input.crop(0, 0, 1, 0); });
    require_throws<std::logic_error>([] { (void)image{}.crop(0, 0, 1, 1); });
    auto moved = std::move(original);
    require_throws<std::logic_error>([&] { (void)original.crop(0, 0, 1, 1); });
    require_throws<std::logic_error>([&] { (void)original.resize(1, 1); });
    require(moved.crop(4, 3, 1, 1).data()[0] == 140);
}

void test_image()
{
    image empty;
    require_empty(empty);
    image::shared_image shared = std::make_shared<image>(4, 3, 2);
    image::shared_const_image readonly = shared;
    image::unique_image unique = std::make_unique<image>(2, 2, 1);
    require(shared->width() == 4 && shared->height() == 3 && shared->channel() == 2);
    require(shared->stride() == 8 && readonly->data() == shared->data());
    for (std::size_t i = 0; i < shared->stride() * shared->height(); ++i)
        require(readonly->data()[i] == 0);

    shared->data()[23] = 42;
    image copied(*shared);
    require(copied.data() != shared->data() && copied.data()[23] == 42);
    copied.data()[23] = 1;
    require(readonly->data()[23] == 42);
    *unique = *shared;
    require(unique->data() != shared->data() && unique->data()[23] == 42);

    auto* address = copied.data();
    image moved(std::move(copied));
    require(moved.data() == address);
    require_empty(copied);
    empty = std::move(moved);
    require(empty.data() == address);
    require_empty(moved);
    image copied_empty(moved);
    require_empty(copied_empty);
    empty = moved;
    require_empty(empty);

    require_throws<std::invalid_argument>([] { image invalid(0, 1, 1); });
    require_throws<std::invalid_argument>([] { image invalid(1, 0, 1); });
    require_throws<std::invalid_argument>([] { image invalid(1, 1, 0); });
    require_throws<std::length_error>([] {
        image invalid((std::numeric_limits<std::size_t>::max)(), 1, 2);
    });
    require_throws<std::length_error>([] {
        image invalid((std::numeric_limits<std::size_t>::max)(), 2, 1);
    });
}

void test_pixel_type()
{
    using visionforge::v1::pixel_type;
    // 기본 인자는 그대로 8비트.
    image byte_image(4, 3, 2);
    require(byte_image.type() == pixel_type::uint8);
    require(byte_image.stride() == 8);

    // float32 는 채널당 4바이트.
    image float_image(4, 3, 2, pixel_type::float32);
    require(float_image.type() == pixel_type::float32);
    require(float_image.stride() == 32);
    float_image.data_f32()[0] = 1234.5f;
    require(float_image.data_f32()[0] == 1234.5f);
    require(float_image.data_f32()[1] == 0.0f);

    // uint8 에서 data_f32 는 논리 오류.
    require_throws<std::logic_error>([&] { (void)byte_image.data_f32(); });

    // crop 은 타입을 보존한다 — float 를 잘라 여전히 float 여야 한다.
    auto cropped = float_image.crop(1, 1, 2, 2);
    require(cropped.type() == pixel_type::float32);
    require(cropped.width() == 2 && cropped.height() == 2);
    require(cropped.stride() == 16);
}

void test_distance_image()
{
    using visionforge::v1::pixel_type;
    // 빈 입력 → 빈 출력.
    require(visionforge::utils::distance_image(image()).width() == 0);

    // 피처 없는 맵 → 전부 무한대.
    image blank(3, 3, 1);
    auto blank_distance = visionforge::utils::distance_image(blank);
    require(blank_distance.type() == pixel_type::float32);
    require(blank_distance.channel() == 1);
    require(std::isinf(blank_distance.data_f32()[0]));

    // 5x5, 피처(0 이 아닌 픽셀) 하나만 (2,2).
    image field(5, 5, 1);
    field.data()[2 * field.stride() + 2] = 255;
    auto distance = visionforge::utils::distance_image(field);
    require(distance.width() == 5 && distance.height() == 5);

    const auto at = [&](std::size_t x, std::size_t y) {
        return distance.data_f32()[y * distance.width() + x];
    };
    const auto near = [](float value, double expected) {
        return std::fabs(value - expected) < 1e-4;
    };
    require(near(at(2, 2), 0.0));    // 피처 자신
    require(near(at(3, 2), 1.0));    // 인접
    require(near(at(2, 3), 1.0));
    require(near(at(3, 3), std::sqrt(2.0)));
    require(near(at(1, 1), std::sqrt(2.0)));
    require(near(at(0, 0), std::sqrt(8.0)));   // 모서리까지 대각선
    require(near(at(4, 4), std::sqrt(8.0)));

    // 두 피처가 있으면 각 위치는 더 가까운 쪽을 고른다.
    image two(9, 1, 1);
    two.data()[0] = 1;
    two.data()[8] = 1;
    auto two_distance = visionforge::utils::distance_image(two);
    require(near(two_distance.data_f32()[0], 0.0));
    require(near(two_distance.data_f32()[8], 0.0));
    require(near(two_distance.data_f32()[4], 4.0));    // 둘 다 4
    require(near(two_distance.data_f32()[2], 2.0));    // 왼쪽 피처가 2

    // 다채널: 어느 채널이든 0 이 아니면 피처.
    image rgb(1, 3, 3);
    rgb.data()[1 * rgb.stride() + 1] = 7;   // 가운데 픽셀, 2채널만 값
    auto rgb_distance = visionforge::utils::distance_image(rgb);
    require(near(rgb_distance.data_f32()[1], 0.0));
    require(near(rgb_distance.data_f32()[0], 1.0));
    require(near(rgb_distance.data_f32()[2], 1.0));
}
}

int main()
{
    try { test_image(); test_resize(); test_crop(); test_pixel_type();
          test_distance_image(); }
    catch (const std::exception& error)
    {
        std::cerr << error.what() << '\n';
        return 1;
    }
    return 0;
}
