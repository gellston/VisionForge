#pragma once

// C#/CLI 인터페이스.
//
// visionforge::v1::image 를 .NET 에 노출한다. 네이티브 객체를 소유하는 방식이라
// IDisposable 을 구현하며, finalizer 로 네이티브 소멸자를 보장한다.
//
// 네이티브 예외는 전부 관리형 예외로 바꿔 넘긴다 -- C# 에서 catch 로 처리할 수
// 있게 하기 위함이다:
//   std::invalid_argument -> System.ArgumentException
//   std::out_of_range     -> System.ArgumentOutOfRangeException  (crop 범위 초과)
//   std::length_error     -> System.ArgumentException
//   std::logic_error      -> System.InvalidOperationException
//   std::runtime_error    -> System.IO.IOException   (파일 읽기/쓰기 실패 등)
//   그 외 std::exception  -> System.Exception
//
// C++/CLI 언어 제약 -- 이 파일을 고칠 때 지킬 것:
//   - 관리형 멤버 함수에는 noexcept / const / volatile 을 붙일 수 없다(C2353/C3842).
//   - 관리형 멤버 함수 안에서는 람다나 지역 클래스를 만들 수 없다(C3923).
//     그래서 예외 변환을 헬퍼 템플릿으로 못 빼고 각 메서드의 try/catch 로 직접 한다.
//   - auto 와 핸들(^)은 같이 쓸 수 없다(C3699) -- 형식을 명시한다.
//   - 소스는 UTF-8 BOM 으로 저장한다(C4819: 코드 페이지 949 경고 방지).

#include "image.hpp"

#include <exception>
#include <stdexcept>

namespace VisionForge
{
    public enum class ResizeInterpolation
    {
        Bilinear = 0,
        Nearest = 1,
    };

    // 네이티브 std::exception 을 관리형 예외로 바꿔 던진다.
    inline void rethrow_as_managed(const char* what)
    {
        throw gcnew System::Exception(gcnew System::String(what));
    }

    // visionforge::v1::image 의 관리형 래퍼. 픽셀 버퍼를 소유한다.
    public ref class Image sealed : public System::IDisposable
    {
    private:
        visionforge::v1::image* native_;

        void release()
        {
            delete native_;
            native_ = nullptr;
        }

        // 네이티브 포인터가 살아있을 때만 쓴다. dispose 후 접근은
        // C# 의 ObjectDisposedException 으로 보고한다.
        visionforge::v1::image* alive()
        {
            if (native_ == nullptr)
                throw gcnew System::ObjectDisposedException("VisionForge.Image");
            return native_;
        }

    public:
        Image(unsigned width, unsigned height, unsigned channel) : native_(nullptr)
        {
            // 네이티브 예외가 관리형 경계를 넘으면 C# 에서 잡히지 않고 프로세스가
            // 종료된다. 지금은 던지지 않아도 나중에 검증이 붙을 수 있으니 번역해둔다.
            try
            {
                native_ = new visionforge::v1::image(width, height, channel);
            }
            catch (const std::invalid_argument& error)
            {
                throw gcnew System::ArgumentException(gcnew System::String(error.what()));
            }
            catch (const std::exception& error)
            {
                throw gcnew System::Exception(gcnew System::String(error.what()));
            }
        }

        // IDisposable.Dispose -- 소멸자를 오버라이드해 네이티브 소멸자를 즉시 호출한다.
        ~Image() { this->!Image(); }

        // finalizer -- Dispose 없이 GC 에 정리될 때도 네이티브 버퍼를 해제한다.
        !Image() { release(); }

        property unsigned Width
        {
            unsigned get() { return native_ ? static_cast<unsigned>(native_->width()) : 0u; }
        }

        property unsigned Height
        {
            unsigned get() { return native_ ? static_cast<unsigned>(native_->height()) : 0u; }
        }

        property unsigned Channel
        {
            unsigned get() { return native_ ? static_cast<unsigned>(native_->channel()) : 0u; }
        }

        // 채널이 행 단위로 직렬화된 한 줄의 바이트 수.
        property unsigned Stride
        {
            unsigned get() { return native_ ? static_cast<unsigned>(native_->stride()) : 0u; }
        }

        // 네이티브 포인터. VisionForge.ShapeMatching 래퍼가 상호 참조할 때만 쓰며,
        // C# 코드에서 직접 역참조해서는 안 된다. dispose 후에는 Zero 가 반환된다.
        property System::IntPtr NativeHandle
        {
            System::IntPtr get() { return System::IntPtr(native_); }
        }

        // 픽셀을 복사해 넣는다. destination.Length 는 stride * height 이상이어야 한다.
        void CopyTo(cli::array<unsigned char>^ destination)
        {
            visionforge::v1::image* image = alive();
            if (destination == nullptr)
                throw gcnew System::ArgumentNullException("destination");
            const std::size_t needed = image->stride() * image->height();
            if (static_cast<std::size_t>(destination->Length) < needed)
                throw gcnew System::ArgumentException("destination is too small");
            const unsigned char* source = static_cast<const unsigned char*>(image->data());
            if (source != nullptr)
                for (std::size_t i = 0; i < needed; ++i)
                    destination[static_cast<int>(i)] = source[i];
        }

        // 픽셀에서 새 이미지를 만든다. source.Length 는 stride * height 이상이어야 한다.
        static Image^ FromBytes(unsigned width, unsigned height, unsigned channel,
                                cli::array<unsigned char>^ source)
        {
            if (source == nullptr)
                throw gcnew System::ArgumentNullException("source");
            Image^ result = gcnew Image(width, height, channel);
            visionforge::v1::image* image = result->alive();
            const std::size_t needed = image->stride() * image->height();
            if (static_cast<std::size_t>(source->Length) < needed)
                throw gcnew System::ArgumentException("source is too small");
            unsigned char* destination = image->data();
            if (destination != nullptr)
                for (std::size_t i = 0; i < needed; ++i)
                    destination[i] = source[static_cast<int>(i)];
            return result;
        }

        // 원본을 바꾸지 않고 새 이미지를 돌려준다.
        Image^ Resize(unsigned width, unsigned height, ResizeInterpolation interpolation)
        {
            const visionforge::v1::resize_interpolation native_interpolation =
                interpolation == ResizeInterpolation::Nearest
                    ? visionforge::v1::resize_interpolation::nearest
                    : visionforge::v1::resize_interpolation::bilinear;
            visionforge::v1::image* image = alive();
            try
            {
                visionforge::v1::image resized =
                    image->resize(width, height, native_interpolation);
                return Own(
                    new visionforge::v1::image(static_cast<visionforge::v1::image&&>(resized)));
            }
            catch (const std::invalid_argument& error)
            {
                throw gcnew System::ArgumentException(gcnew System::String(error.what()));
            }
            // out_of_range / length_error 는 logic_error 의 파생이라 아래 logic_error
            // catch 에 앞서야 잡힌다. image::crop() 은 out_of_range 를 던진다.
            catch (const std::out_of_range& error)
            {
                throw gcnew System::ArgumentOutOfRangeException(
                    "crop", gcnew System::String(error.what()));
            }
            catch (const std::length_error& error)
            {
                throw gcnew System::ArgumentException(gcnew System::String(error.what()));
            }
            catch (const std::logic_error& error)
            {
                throw gcnew System::InvalidOperationException(gcnew System::String(error.what()));
            }
            catch (const std::exception& error)
            {
                rethrow_as_managed(error.what());
            }
            return nullptr;
        }

        // [x, x + width) x [y, y + height) 를 복사한다. 범위를 벗나면 예외.
        Image^ Crop(unsigned x, unsigned y, unsigned width, unsigned height)
        {
            visionforge::v1::image* image = alive();
            try
            {
                visionforge::v1::image cropped = image->crop(x, y, width, height);
                return Own(
                    new visionforge::v1::image(static_cast<visionforge::v1::image&&>(cropped)));
            }
            catch (const std::invalid_argument& error)
            {
                throw gcnew System::ArgumentException(gcnew System::String(error.what()));
            }
            // out_of_range / length_error 는 logic_error 의 파생이라 아래 logic_error
            // catch 에 앞서야 잡힌다. image::crop() 은 out_of_range 를 던진다.
            catch (const std::out_of_range& error)
            {
                throw gcnew System::ArgumentOutOfRangeException(
                    "crop", gcnew System::String(error.what()));
            }
            catch (const std::length_error& error)
            {
                throw gcnew System::ArgumentException(gcnew System::String(error.what()));
            }
            catch (const std::logic_error& error)
            {
                throw gcnew System::InvalidOperationException(gcnew System::String(error.what()));
            }
            catch (const std::exception& error)
            {
                rethrow_as_managed(error.what());
            }
            return nullptr;
        }

        // 네이티브 소유권을 넘겨 managed wrapper 를 만든다. 이미 네이티브 객체를
        // 갖고 있는 래퍼(shape_matching_cli)가 이 타입을 만들 때 쓴다.
        static Image^ Own(visionforge::v1::image* native)
        {
            Image^ result = gcnew Image(1, 1, 1);
            result->release();
            result->native_ = native;
            return result;
        }
    };
}
