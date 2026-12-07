#pragma once

// C#/CLI 인터페이스 -- shape_matching.
//
// visionforge::v1::shape_matching::gradient_matcher 및 옵션/결과 구조체를 .NET 에 노출한다.
// image_cli 의 VisionForge.Image 를 인자로 받으므로 두 어셈블리를 같이 배포한다.
//
// 네이티브 예외는 전부 관리형 예외로 바꾼다:
//   std::invalid_argument -> System.ArgumentException
//   std::logic_error      -> System.InvalidOperationException
//   std::runtime_error    -> System.IO.IOException   (save/load 파일 오류)
//   그 외 std::exception  -> System.Exception
//
// image_cli.h 의 C++/CLI 제약이 그대로 적용된다:
//   관리형 멤버에 noexcept/const 금지, 멤버 함수 안 람다 금지, auto^ 금지,
//   UTF-8 BOM 필수.

#include "image.hpp"
#include "shape_matching.hpp"
#include "chamfer_matching.hpp"

#include <exception>
#include <msclr/marshal_cppstd.h>
#include <stdexcept>
#include <string>
#include <windows.h>
#include <vcclr.h>

// marshal_as<String^, std::string> 는 UTF-8 을 돌려주는데 네이티브 는
// std::ifstream(ANSI/ACP 경로) 로 파일을 연다. 두 값이 어긋나 한글 사용자
// 홈(C:/Users/구봉회/...)에서는 Save/Load 가 파일을 못 열었다. ACP 로 변환해
// 넘기면 시스템 코드페이지(한글 윈도우=CP949)와 ifstream 이 같은 바이트를 본다.
static std::string to_ansi_path(System::String^ path)
{
    if (path == nullptr)
        throw gcnew System::ArgumentNullException("path");
    pin_ptr<const wchar_t> chars = PtrToStringChars(path);
    const int length = static_cast<int>(wcslen(chars));
    if (length == 0)
        return {};
    const int bytes = ::WideCharToMultiByte(CP_ACP, 0, chars, length,
                                             nullptr, 0, nullptr, nullptr);
    if (bytes <= 0)
        throw gcnew System::IO::IOException("Cannot convert the path encoding");
    std::string out(static_cast<std::size_t>(bytes), '\0');
    ::WideCharToMultiByte(CP_ACP, 0, chars, length, &out[0], bytes, nullptr, nullptr);
    return out;
}

namespace VisionForge
{
    public ref class GradientMatchPoint sealed
    {
    public:
        GradientMatchPoint(double x, double y)
        {
            X = x;
            Y = y;
        }
        property double X;
        property double Y;
    };

    public ref class GradientRotationCorners sealed
    {
    public:
        explicit GradientRotationCorners(double angle)
        {
            AngleDegrees = angle;
            TopLeft = gcnew GradientMatchPoint(0.0, 0.0);
            TopRight = gcnew GradientMatchPoint(0.0, 0.0);
            BottomLeft = gcnew GradientMatchPoint(0.0, 0.0);
            BottomRight = gcnew GradientMatchPoint(0.0, 0.0);
        }
        property double AngleDegrees;
        property GradientMatchPoint^ TopLeft;
        property GradientMatchPoint^ TopRight;
        property GradientMatchPoint^ BottomLeft;
        property GradientMatchPoint^ BottomRight;
    };

    // 찾은 한 객체. 항상 minimum_score 를 통과한 결과라 Found 는 항상 true 이며,
    // match() 가 빈 배열을 돌려주었다는 뜻이 곧 "못 찾았다"이다.
    public ref class GradientMatchResult sealed
    {
    public:
        GradientMatchResult(bool found, double x, double y, double angleDegrees, double score,
                         GradientMatchPoint^ topLeft, GradientMatchPoint^ topRight,
                         GradientMatchPoint^ bottomLeft, GradientMatchPoint^ bottomRight)
        {
            Found = found;
            X = x;
            Y = y;
            AngleDegrees = angleDegrees;
            Score = score;
            TopLeft = topLeft;
            TopRight = topRight;
            BottomLeft = bottomLeft;
            BottomRight = bottomRight;
        }
        property bool Found;
        property double X;
        property double Y;
        property double AngleDegrees;
        property double Score;
        property GradientMatchPoint^ TopLeft;
        property GradientMatchPoint^ TopRight;
        property GradientMatchPoint^ BottomLeft;
        property GradientMatchPoint^ BottomRight;
    };

    // visionforge::v1::shape_matching::gradient_match_options 와 1:1 대응. 필드가 네이티브에 추가되면
    // 이 클래스에도 반드시 추가한다(AGENTS.md 의 C# 동기화 규칙).
    public ref class GradientMatchOptions sealed
    {
    public:
        // 네이티브 gradient_match_options 의 필드 초기값과 정확히 같아야 한다.
        // managed 속성은 기본적으로 0/false 이라, 네이티브 기본값을 복사하지
        // 않으면 일부 필드만 지정한 C# 코드가 validate_options 에 막힌다
        // (std::invalid_argument: Invalid shape matching options).
        GradientMatchOptions()
        {
            PyramidLevels = 3;
            RotationMinDegrees = -180.0;
            RotationMaxDegrees = 180.0;
            RotationStepDegrees = 5.0;
            MinimumScore = 0.7;
            GradientThreshold = 8.0;
            MaximumFeatures = 512;
            CandidateCount = 32;
            RefinePositionRadius = 2;
            RefineAngleSteps = 1;
            EdgeCountThreshold = 0;
            DirectRefine = false;
            MaxMatches = 8;
            NmsRadius = 0;
            NmsAngleDegrees = 30.0;
            SearchStep = 1;
            AngleScanStep = 1;
            ParallelThreads = 0;
        }
        property unsigned PyramidLevels;
        property double RotationMinDegrees;
        property double RotationMaxDegrees;
        property double RotationStepDegrees;
        property double MinimumScore;
        property double GradientThreshold;
        property unsigned MaximumFeatures;
        property unsigned CandidateCount;
        property unsigned RefinePositionRadius;
        property unsigned RefineAngleSteps;
        property unsigned EdgeCountThreshold;
        property bool DirectRefine;
        property unsigned MaxMatches;
        property unsigned NmsRadius;
        property double NmsAngleDegrees;
        property bool PositionNms;
        property unsigned PositionNmsRadius;
        property unsigned SearchStep;
        property unsigned AngleScanStep;
        property unsigned ParallelThreads;
    };

    public ref class GradientMatcher sealed : public System::IDisposable
    {
    private:
        visionforge::v1::shape_matching::gradient_matcher* native_;

        void release()
        {
            delete native_;
            native_;
            native_ = nullptr;
        }

        visionforge::v1::shape_matching::gradient_matcher* alive()
        {
            if (native_ == nullptr)
                throw gcnew System::ObjectDisposedException("VisionForge.GradientMatcher");
            return native_;
        }

        // 옵션 구조체를 네이티브로 복사한다. GradientMatchOptions 의 값은
        // validate_options 검증을 통과해야 하므로 실패 시 그대로 예외를 넘긴다.
        visionforge::v1::shape_matching::gradient_match_options to_native(GradientMatchOptions^ source)
        {
            visionforge::v1::shape_matching::gradient_match_options target;
            if (source == nullptr)
                return target;
            target.pyramid_levels = source->PyramidLevels;
            target.rotation_min_degrees = source->RotationMinDegrees;
            target.rotation_max_degrees = source->RotationMaxDegrees;
            target.rotation_step_degrees = source->RotationStepDegrees;
            target.minimum_score = source->MinimumScore;
            target.gradient_threshold = source->GradientThreshold;
            target.maximum_features = source->MaximumFeatures;
            target.candidate_count = source->CandidateCount;
            target.refine_position_radius = source->RefinePositionRadius;
            target.refine_angle_steps = source->RefineAngleSteps;
            target.edge_count_threshold = source->EdgeCountThreshold;
            target.direct_refine = source->DirectRefine;
            target.max_matches = source->MaxMatches;
            target.nms_radius = source->NmsRadius;
            target.nms_angle_degrees = source->NmsAngleDegrees;
            target.search_step = source->SearchStep;
            target.angle_scan_step = source->AngleScanStep;
            target.parallel_threads = source->ParallelThreads;
            target.position_nms = source->PositionNms;
            target.position_nms_radius = source->PositionNmsRadius;
            return target;
        }

        GradientMatchOptions^ from_native(const visionforge::v1::shape_matching::gradient_match_options& source)
        {
            GradientMatchOptions^ result = gcnew GradientMatchOptions();
            result->PyramidLevels = static_cast<unsigned>(source.pyramid_levels);
            result->RotationMinDegrees = source.rotation_min_degrees;
            result->RotationMaxDegrees = source.rotation_max_degrees;
            result->RotationStepDegrees = source.rotation_step_degrees;
            result->MinimumScore = source.minimum_score;
            result->GradientThreshold = source.gradient_threshold;
            result->MaximumFeatures = static_cast<unsigned>(source.maximum_features);
            result->CandidateCount = static_cast<unsigned>(source.candidate_count);
            result->RefinePositionRadius = static_cast<unsigned>(source.refine_position_radius);
            result->RefineAngleSteps = static_cast<unsigned>(source.refine_angle_steps);
            result->EdgeCountThreshold = static_cast<unsigned>(source.edge_count_threshold);
            result->DirectRefine = source.direct_refine;
            result->MaxMatches = static_cast<unsigned>(source.max_matches);
            result->NmsRadius = static_cast<unsigned>(source.nms_radius);
            result->NmsAngleDegrees = source.nms_angle_degrees;
            result->SearchStep = static_cast<unsigned>(source.search_step);
            result->AngleScanStep = static_cast<unsigned>(source.angle_scan_step);
            result->ParallelThreads = static_cast<unsigned>(source.parallel_threads);
            result->PositionNms = source.position_nms;
            result->PositionNmsRadius = static_cast<unsigned>(source.position_nms_radius);
            return result;
        }

    public:
        GradientMatcher() : native_(new visionforge::v1::shape_matching::gradient_matcher()) {}

        explicit GradientMatcher(GradientMatchOptions^ options) : native_(nullptr)
        {
            const visionforge::v1::shape_matching::gradient_match_options native_options = to_native(options);
            // 네이티브 예외가 관리형 경계를 그냥 넘으면 C# 에서 잡히지 않고
            // 프로세스가 종료된다(0xC000013A). 생성자도 반드시 번역한다.
            try
            {
                native_ = new visionforge::v1::shape_matching::gradient_matcher(native_options);
            }
            catch (const std::invalid_argument& error)
            {
                throw gcnew System::ArgumentException(gcnew System::String(error.what()));
            }
            catch (const std::logic_error& error)
            {
                throw gcnew System::InvalidOperationException(gcnew System::String(error.what()));
            }
            catch (const std::exception& error)
            {
                throw gcnew System::Exception(gcnew System::String(error.what()));
            }
        }

        ~GradientMatcher() { this->!GradientMatcher(); }
        !GradientMatcher() { release(); }

        // set_template() 은 원본 픽셀을 보관하지 않고 특징만 추출한다.
        void SetTemplate(Image^ templateImage)
        {
            SetTemplate(templateImage, nullptr);
        }

        // dontCareRects 는 x,y,w,h 를 4개씩 이어붙인 평면 배열.
        // 사각형 안의 특징은 등록 단계에서 버려진다.
        void SetTemplate(Image^ templateImage, cli::array<unsigned int>^ dontCareRects)
        {
            if (templateImage == nullptr)
                throw gcnew System::ArgumentNullException("templateImage");
            visionforge::v1::image* native_image =
                reinterpret_cast<visionforge::v1::image*>(templateImage->NativeHandle.ToPointer());
            if (native_image == nullptr)
                throw gcnew System::ObjectDisposedException("VisionForge.Image");
            visionforge::v1::shape_matching::gradient_matcher* matcher = alive();
            std::vector<visionforge::v1::shape_matching::gradient_match_rect> rects;
            if (dontCareRects != nullptr)
            {
                if (dontCareRects->Length % 4 != 0)
                    throw gcnew System::ArgumentException(
                        "dontCareRects must be x,y,w,h quadruples");
                for (int i = 0; i + 3 < dontCareRects->Length; i += 4)
                    rects.push_back({static_cast<int>(dontCareRects[i]),
                                     static_cast<int>(dontCareRects[i + 1]),
                                     static_cast<int>(dontCareRects[i + 2]),
                                     static_cast<int>(dontCareRects[i + 3])});
            }
            try
            {
                matcher->set_template(*native_image, rects);
            }
            catch (const std::invalid_argument& error)
            {
                throw gcnew System::ArgumentException(gcnew System::String(error.what()));
            }
            catch (const std::logic_error& error)
            {
                throw gcnew System::InvalidOperationException(gcnew System::String(error.what()));
            }
            catch (const std::exception& error)
            {
                throw gcnew System::Exception(gcnew System::String(error.what()));
            }
        }

        void ClearTemplate()
        {
            alive()->clear_template();
        }

        property bool HasTemplate
        {
            bool get() { return native_ != nullptr && native_->has_template(); }
        }

        property GradientMatchOptions^ Options
        {
            GradientMatchOptions^ get()
            {
                visionforge::v1::shape_matching::gradient_matcher* matcher = alive();
                return from_native(matcher->options());
            }
            void set(GradientMatchOptions^ value)
            {
                if (value == nullptr)
                    throw gcnew System::ArgumentNullException("value");
                const visionforge::v1::shape_matching::gradient_match_options native_options = to_native(value);
                // 네이티브 예외가 관리형 경계를 넘으면 C# 에서 잡히지 않으므로
                // 생성자와 같은 방식으로 번역한다.
                try
                {
                    alive()->set_options(native_options);
                }
                catch (const std::invalid_argument& error)
                {
                    throw gcnew System::ArgumentException(gcnew System::String(error.what()));
                }
                catch (const std::logic_error& error)
                {
                    throw gcnew System::InvalidOperationException(gcnew System::String(error.what()));
                }
                catch (const std::exception& error)
                {
                    throw gcnew System::Exception(gcnew System::String(error.what()));
                }
            }
        }

        // 찾은 객체 전부를 점수 내림차순으로 돌려준다. 비어 있으면 못 찾은 것이다.
        array<GradientMatchResult^>^ Match(Image^ source)
        {
            if (source == nullptr)
                throw gcnew System::ArgumentNullException("source");
            visionforge::v1::image* native_image =
                reinterpret_cast<visionforge::v1::image*>(source->NativeHandle.ToPointer());
            if (native_image == nullptr)
                throw gcnew System::ObjectDisposedException("VisionForge.Image");
            visionforge::v1::shape_matching::gradient_matcher* matcher = alive();
            std::vector<visionforge::v1::shape_matching::gradient_match_result> matches;
            try
            {
                matches = matcher->match(*native_image);
            }
            catch (const std::invalid_argument& error)
            {
                throw gcnew System::ArgumentException(gcnew System::String(error.what()));
            }
            catch (const std::logic_error& error)
            {
                throw gcnew System::InvalidOperationException(gcnew System::String(error.what()));
            }
            catch (const std::exception& error)
            {
                throw gcnew System::Exception(gcnew System::String(error.what()));
            }

            array<GradientMatchResult^>^ results =
                gcnew array<GradientMatchResult^>(static_cast<int>(matches.size()));
            for (std::size_t i = 0; i < matches.size(); ++i)
            {
                const visionforge::v1::shape_matching::gradient_match_result& item = matches[i];
                results[static_cast<int>(i)] = gcnew GradientMatchResult(
                    item.found, item.x, item.y, item.angle_degrees, item.score,
                    gcnew GradientMatchPoint(item.top_left.x, item.top_left.y),
                    gcnew GradientMatchPoint(item.top_right.x, item.top_right.y),
                    gcnew GradientMatchPoint(item.bottom_left.x, item.bottom_left.y),
                    gcnew GradientMatchPoint(item.bottom_right.x, item.bottom_right.y));
            }
            return results;
        }

        array<GradientRotationCorners^>^ RotatedTemplateCorners()
        {
            visionforge::v1::shape_matching::gradient_matcher* matcher = alive();
            const std::vector<visionforge::v1::shape_matching::gradient_rotation_corners> corners =
                matcher->rotated_template_corners();
            array<GradientRotationCorners^>^ results =
                gcnew array<GradientRotationCorners^>(static_cast<int>(corners.size()));
            for (std::size_t i = 0; i < corners.size(); ++i)
            {
                const visionforge::v1::shape_matching::gradient_rotation_corners& item = corners[i];
                GradientRotationCorners^ entry = gcnew GradientRotationCorners(item.angle_degrees);
                entry->TopLeft = gcnew GradientMatchPoint(item.top_left.x, item.top_left.y);
                entry->TopRight = gcnew GradientMatchPoint(item.top_right.x, item.top_right.y);
                entry->BottomLeft = gcnew GradientMatchPoint(item.bottom_left.x, item.bottom_left.y);
                entry->BottomRight = gcnew GradientMatchPoint(item.bottom_right.x, item.bottom_right.y);
                results[static_cast<int>(i)] = entry;
            }
            return results;
        }

        // set_template() 이 계산한 결과(옵션 + 템플릿 특징 + 회전 캐시)를 파일로 쓴다.
        void Save(System::String^ path)
        {
            visionforge::v1::shape_matching::gradient_matcher* matcher = alive();
            const std::string native_path = to_ansi_path(path);
            try
            {
                matcher->save(native_path);
            }
            catch (const std::logic_error& error)
            {
                throw gcnew System::InvalidOperationException(gcnew System::String(error.what()));
            }
            catch (const std::runtime_error& error)
            {
                throw gcnew System::IO::IOException(gcnew System::String(error.what()));
            }
            catch (const std::exception& error)
            {
                throw gcnew System::Exception(gcnew System::String(error.what()));
            }
        }

        // 파일의 값으로 옵션을 포함한 상태 전체를 교체한다. 실패 시 자기 상태 불변.
        void Load(System::String^ path)
        {
            visionforge::v1::shape_matching::gradient_matcher* matcher = alive();
            const std::string native_path = to_ansi_path(path);
            try
            {
                matcher->load(native_path);
            }
            catch (const std::runtime_error& error)
            {
                throw gcnew System::IO::IOException(gcnew System::String(error.what()));
            }
            catch (const std::exception& error)
            {
                throw gcnew System::Exception(gcnew System::String(error.what()));
            }
        }
    };


    // ---- chamfer matching: 같은 shape_matching 대분류의 거리변환 구현 ----

    public ref class ChamferMatchPoint sealed
    {
    public:
        ChamferMatchPoint(double x, double y)
        {
            X = x;
            Y = y;
        }
        property double X;
        property double Y;
    };

    public ref class ChamferRotationCorners sealed
    {
    public:
        explicit ChamferRotationCorners(double angle)
        {
            AngleDegrees = angle;
            TopLeft = gcnew ChamferMatchPoint(0.0, 0.0);
            TopRight = gcnew ChamferMatchPoint(0.0, 0.0);
            BottomLeft = gcnew ChamferMatchPoint(0.0, 0.0);
            BottomRight = gcnew ChamferMatchPoint(0.0, 0.0);
        }
        property double AngleDegrees;
        property ChamferMatchPoint^ TopLeft;
        property ChamferMatchPoint^ TopRight;
        property ChamferMatchPoint^ BottomLeft;
        property ChamferMatchPoint^ BottomRight;
    };

    public ref class ChamferMatchResult sealed
    {
    public:
        ChamferMatchResult(bool found, double x, double y, double angleDegrees, double score,
                           ChamferMatchPoint^ topLeft, ChamferMatchPoint^ topRight,
                           ChamferMatchPoint^ bottomLeft, ChamferMatchPoint^ bottomRight)
        {
            Found = found;
            X = x;
            Y = y;
            AngleDegrees = angleDegrees;
            Score = score;
            TopLeft = topLeft;
            TopRight = topRight;
            BottomLeft = bottomLeft;
            BottomRight = bottomRight;
        }
        property bool Found;
        property double X;
        property double Y;
        property double AngleDegrees;
        property double Score;
        property ChamferMatchPoint^ TopLeft;
        property ChamferMatchPoint^ TopRight;
        property ChamferMatchPoint^ BottomLeft;
        property ChamferMatchPoint^ BottomRight;
    };

    // 네이티브 chamfer_match_options 와 1:1. 초기값은 네이티브 기본값과 같아야
    // 한다(AGENTS.md 의 C# 동기화 규칙).
    public ref class ChamferMatchOptions sealed
    {
    public:
        ChamferMatchOptions()
        {
            PyramidLevels = 3;
            RotationMinDegrees = -180.0;
            RotationMaxDegrees = 180.0;
            RotationStepDegrees = 5.0;
            MinimumScore = 0.7;
            MaximumDistance = 4.0;
            EdgeThreshold = 0.0;
            MaximumPoints = 1024;
            ScanPoints = 128;
            SearchStep = 1;
            AngleScanStep = 1;
            CandidateCount = 32;
            RefinePositionRadius = 2;
            RefineAngleSteps = 1;
            MaxMatches = 8;
            NmsRadius = 0;
            NmsAngleDegrees = 30.0;
            PositionNms = false;
            PositionNmsRadius = 32;
        }
        property unsigned PyramidLevels;
        property double RotationMinDegrees;
        property double RotationMaxDegrees;
        property double RotationStepDegrees;
        property double MinimumScore;
        property double MaximumDistance;
        property double EdgeThreshold;
        property unsigned MaximumPoints;
        property unsigned ScanPoints;
        property unsigned SearchStep;
        property unsigned AngleScanStep;
        property unsigned CandidateCount;
        property unsigned RefinePositionRadius;
        property unsigned RefineAngleSteps;
        property unsigned MaxMatches;
        property unsigned NmsRadius;
        property double NmsAngleDegrees;
        property bool PositionNms;
        property unsigned PositionNmsRadius;
    };

    // 챔퍼 매처. gradient_matcher 와 같은 수명 관리·예외 번역 규칙을 따른다.
    // 차이점: 템플릿은 엣지 점 집합으로 등록되고(무시영역 없음), 저장/불러오기는
    // 아직 없다. 점수는 1 - 평균거리를 maximum_distance 로 나눈 0..1 유사도.
    public ref class ChamferMatcher sealed : public System::IDisposable
    {
    private:
        visionforge::v1::shape_matching::chamfer_matcher* native_;

        void release()
        {
            delete native_;
            native_ = nullptr;
        }

        visionforge::v1::shape_matching::chamfer_matcher* alive()
        {
            if (native_ == nullptr)
                throw gcnew System::ObjectDisposedException("VisionForge.ChamferMatcher");
            return native_;
        }

        visionforge::v1::shape_matching::chamfer_match_options to_native(ChamferMatchOptions^ source)
        {
            visionforge::v1::shape_matching::chamfer_match_options target;
            if (source == nullptr)
                return target;
            target.pyramid_levels = source->PyramidLevels;
            target.rotation_min_degrees = source->RotationMinDegrees;
            target.rotation_max_degrees = source->RotationMaxDegrees;
            target.rotation_step_degrees = source->RotationStepDegrees;
            target.minimum_score = source->MinimumScore;
            target.maximum_distance = source->MaximumDistance;
            target.edge_threshold = source->EdgeThreshold;
            target.maximum_points = source->MaximumPoints;
            target.scan_points = source->ScanPoints;
            target.search_step = source->SearchStep;
            target.angle_scan_step = source->AngleScanStep;
            target.candidate_count = source->CandidateCount;
            target.refine_position_radius = source->RefinePositionRadius;
            target.refine_angle_steps = source->RefineAngleSteps;
            target.max_matches = source->MaxMatches;
            target.nms_radius = source->NmsRadius;
            target.nms_angle_degrees = source->NmsAngleDegrees;
            target.position_nms = source->PositionNms;
            target.position_nms_radius = source->PositionNmsRadius;
            return target;
        }

        ChamferMatchOptions^ from_native(const visionforge::v1::shape_matching::chamfer_match_options& source)
        {
            ChamferMatchOptions^ result = gcnew ChamferMatchOptions();
            result->PyramidLevels = static_cast<unsigned>(source.pyramid_levels);
            result->RotationMinDegrees = source.rotation_min_degrees;
            result->RotationMaxDegrees = source.rotation_max_degrees;
            result->RotationStepDegrees = source.rotation_step_degrees;
            result->MinimumScore = source.minimum_score;
            result->MaximumDistance = source.maximum_distance;
            result->EdgeThreshold = source.edge_threshold;
            result->MaximumPoints = static_cast<unsigned>(source.maximum_points);
            result->ScanPoints = static_cast<unsigned>(source.scan_points);
            result->SearchStep = static_cast<unsigned>(source.search_step);
            result->AngleScanStep = static_cast<unsigned>(source.angle_scan_step);
            result->CandidateCount = static_cast<unsigned>(source.candidate_count);
            result->RefinePositionRadius = static_cast<unsigned>(source.refine_position_radius);
            result->RefineAngleSteps = static_cast<unsigned>(source.refine_angle_steps);
            result->MaxMatches = static_cast<unsigned>(source.max_matches);
            result->NmsRadius = static_cast<unsigned>(source.nms_radius);
            result->NmsAngleDegrees = source.nms_angle_degrees;
            result->PositionNms = source.position_nms;
            result->PositionNmsRadius = static_cast<unsigned>(source.position_nms_radius);
            return result;
        }

    public:
        ChamferMatcher() : native_(new visionforge::v1::shape_matching::chamfer_matcher()) {}

        explicit ChamferMatcher(ChamferMatchOptions^ options) : native_(nullptr)
        {
            const visionforge::v1::shape_matching::chamfer_match_options native_options = to_native(options);
            // 네이티브 예외가 관리형 경계를 넘으면 C# 에서 잡히지 않는다.
            try
            {
                native_ = new visionforge::v1::shape_matching::chamfer_matcher(native_options);
            }
            catch (const std::invalid_argument& error)
            {
                throw gcnew System::ArgumentException(gcnew System::String(error.what()));
            }
            catch (const std::logic_error& error)
            {
                throw gcnew System::InvalidOperationException(gcnew System::String(error.what()));
            }
            catch (const std::exception& error)
            {
                throw gcnew System::Exception(gcnew System::String(error.what()));
            }
        }

        ~ChamferMatcher() { this->!ChamferMatcher(); }
        !ChamferMatcher() { release(); }

        void SetTemplate(Image^ templateImage)
        {
            if (templateImage == nullptr)
                throw gcnew System::ArgumentNullException("templateImage");
            visionforge::v1::image* native_image =
                reinterpret_cast<visionforge::v1::image*>(templateImage->NativeHandle.ToPointer());
            if (native_image == nullptr)
                throw gcnew System::ObjectDisposedException("VisionForge.Image");
            visionforge::v1::shape_matching::chamfer_matcher* matcher = alive();
            try
            {
                matcher->set_template(*native_image);
            }
            catch (const std::invalid_argument& error)
            {
                throw gcnew System::ArgumentException(gcnew System::String(error.what()));
            }
            catch (const std::logic_error& error)
            {
                throw gcnew System::InvalidOperationException(gcnew System::String(error.what()));
            }
            catch (const std::exception& error)
            {
                throw gcnew System::Exception(gcnew System::String(error.what()));
            }
        }

        void ClearTemplate()
        {
            alive()->clear_template();
        }

        property bool HasTemplate
        {
            bool get() { return native_ != nullptr && native_->has_template(); }
        }

        property ChamferMatchOptions^ Options
        {
            ChamferMatchOptions^ get()
            {
                visionforge::v1::shape_matching::chamfer_matcher* matcher = alive();
                return from_native(matcher->options());
            }
            void set(ChamferMatchOptions^ value)
            {
                if (value == nullptr)
                    throw gcnew System::ArgumentNullException("value");
                const visionforge::v1::shape_matching::chamfer_match_options native_options = to_native(value);
                try
                {
                    alive()->set_options(native_options);
                }
                catch (const std::invalid_argument& error)
                {
                    throw gcnew System::ArgumentException(gcnew System::String(error.what()));
                }
                catch (const std::logic_error& error)
                {
                    throw gcnew System::InvalidOperationException(gcnew System::String(error.what()));
                }
                catch (const std::exception& error)
                {
                    throw gcnew System::Exception(gcnew System::String(error.what()));
                }
            }
        }

        array<ChamferMatchResult^>^ Match(Image^ source)
        {
            if (source == nullptr)
                throw gcnew System::ArgumentNullException("source");
            visionforge::v1::image* native_image =
                reinterpret_cast<visionforge::v1::image*>(source->NativeHandle.ToPointer());
            if (native_image == nullptr)
                throw gcnew System::ObjectDisposedException("VisionForge.Image");
            visionforge::v1::shape_matching::chamfer_matcher* matcher = alive();
            std::vector<visionforge::v1::shape_matching::chamfer_match_result> matches;
            try
            {
                matches = matcher->match(*native_image);
            }
            catch (const std::invalid_argument& error)
            {
                throw gcnew System::ArgumentException(gcnew System::String(error.what()));
            }
            catch (const std::logic_error& error)
            {
                throw gcnew System::InvalidOperationException(gcnew System::String(error.what()));
            }
            catch (const std::exception& error)
            {
                throw gcnew System::Exception(gcnew System::String(error.what()));
            }

            array<ChamferMatchResult^>^ results =
                gcnew array<ChamferMatchResult^>(static_cast<int>(matches.size()));
            for (std::size_t i = 0; i < matches.size(); ++i)
            {
                const visionforge::v1::shape_matching::chamfer_match_result& item = matches[i];
                results[static_cast<int>(i)] = gcnew ChamferMatchResult(
                    item.found, item.x, item.y, item.angle_degrees, item.score,
                    gcnew ChamferMatchPoint(item.top_left.x, item.top_left.y),
                    gcnew ChamferMatchPoint(item.top_right.x, item.top_right.y),
                    gcnew ChamferMatchPoint(item.bottom_left.x, item.bottom_left.y),
                    gcnew ChamferMatchPoint(item.bottom_right.x, item.bottom_right.y));
            }
            return results;
        }

        array<ChamferRotationCorners^>^ RotatedTemplateCorners()
        {
            visionforge::v1::shape_matching::chamfer_matcher* matcher = alive();
            const auto corners = matcher->rotated_template_corners();
            array<ChamferRotationCorners^>^ results =
                gcnew array<ChamferRotationCorners^>(static_cast<int>(corners.size()));
            for (std::size_t i = 0; i < corners.size(); ++i)
            {
                const auto& item = corners[i];
                ChamferRotationCorners^ box = gcnew ChamferRotationCorners(item.angle_degrees);
                box->TopLeft = gcnew ChamferMatchPoint(item.top_left.x, item.top_left.y);
                box->TopRight = gcnew ChamferMatchPoint(item.top_right.x, item.top_right.y);
                box->BottomLeft = gcnew ChamferMatchPoint(item.bottom_left.x, item.bottom_left.y);
                box->BottomRight = gcnew ChamferMatchPoint(item.bottom_right.x, item.bottom_right.y);
                results[static_cast<int>(i)] = box;
            }
            return results;
        }
    };
}
