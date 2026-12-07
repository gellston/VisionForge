// C# 래퍼 테스트.
//
// 네이티브 테스트(shape_matching_tests)와 같은 방식을 쓴다: 별도 프레임워크 없이
// Require() 로 단언하고 main 이 0을 반환하면 통과한다. 네이티브 테스트가 덮는
// 매칭 경로를 C# 인터페이스로도 한 번 더 걷는 것이 목적이다 -- 네이티브가
// 통과해도 래퍼가 잘못됐으면 C# 에서는 실패한다.

using System;
using System.IO;
using VisionForge;

namespace VisionForgeTests
{
    internal static class Program
    {
        private static int failures;
        private static int checks;

        private static void Require(bool condition, string message)
        {
            checks++;
            if (condition)
            {
                Console.WriteLine("PASS  " + message);
            }
            else
            {
                failures++;
                Console.WriteLine("FAIL  " + message);
            }
        }

        // 네이티브 test_matching 이 쓰는 템플릿. L 자 모양이라 회전 방향이 잡힌다.
        // CopyTo 는 이미지 -> 배열 읽기만 한다. 픽셀을 넣으려면 FromBytes 로
        // 새 이미지를 만들어야 한다(아래 두 곳에서 CopyTo 를 잘못 써서
        // 그린 값이 0 으로 덮였다).
        private static Image Pattern(uint width = 25, uint height = 23)
        {
            var pixels = new byte[width * height];
            void Fill(uint x0, uint x1, uint y0, uint y1, byte value)
            {
                for (uint y = y0; y <= y1; ++y)
                    for (uint x = x0; x <= x1; ++x)
                        pixels[y * width + x] = value;
            }
            Fill(4, 7, 3, 18, 230);
            Fill(7, 20, 15, 18, 230);
            Fill(16, 19, 5, 8, 170);
            return Image.FromBytes(width, height, 1, pixels);
        }

        // 네이티브 scene() 과 동일: (cx, cy) 를 중심으로 angle 도 회전시켜
        // 96 x 88 캔버스에 그린다. 배경은 0.
        private static Image Scene(Image model, double cx, double cy, double angle)
        {
            const double pi = 3.14159265358979323846;
            var pixels = new byte[96 * 88];
            var modelPixels = new byte[model.Stride * model.Height];
            model.CopyTo(modelPixels);

            double Sample(double x, double y)
            {
                if (x < 0 || y < 0 || x >= model.Width || y >= model.Height)
                    return 0.0;
                return modelPixels[(int)y * (int)model.Stride + (int)x];
            }

            double c = Math.Cos(angle * pi / 180.0);
            double s = Math.Sin(angle * pi / 180.0);
            for (uint y = 0; y < 88; ++y)
            {
                for (uint x = 0; x < 96; ++x)
                {
                    double dx = x - cx;
                    double dy = y - cy;
                    double tx = c * dx + s * dy + (model.Width - 1.0) / 2.0;
                    double ty = -s * dx + c * dy + (model.Height - 1.0) / 2.0;
                    int ix = (int)Math.Floor(tx), iy = (int)Math.Floor(ty);
                    double fx = tx - ix, fy = ty - iy;
                    double value = (1.0 - fy) * ((1.0 - fx) * Sample(ix, iy) + fx * Sample(ix + 1, iy))
                                 + fy * ((1.0 - fx) * Sample(ix, iy + 1) + fx * Sample(ix + 1, iy + 1));
                    pixels[y * 96 + x] = (byte)Math.Clamp((long)Math.Round(value), 0, 255);
                }
            }
            return Image.FromBytes(96, 88, 1, pixels);
        }

        private static void CheckLocation(GradientMatchResult match, double x, double y,
                                          double angle, string label)
        {
            checks++;
            if (match == null || !match.Found)
            {
                failures++;
                Console.WriteLine("FAIL  " + label + ": 찾지 못함");
                return;
            }
            Console.WriteLine("PASS  " + label + " center=" + match.X + "," + match.Y +
                              " angle=" + match.AngleDegrees + " score=" + match.Score);
            Require(Math.Sqrt((match.X - x) * (match.X - x) + (match.Y - y) * (match.Y - y)) <= 1.5,
                    label + " 위치 오차 1.5px 이내");
            Require(Math.Abs(match.AngleDegrees - angle) <= 5.0,
                    label + " 각도 오차 5도 이내");
            Require(match.Score >= 0.65 && match.Score <= 1.0,
                    label + " 점수 범위 (score=" + match.Score + ")");
        }

        // ---- 이미지 ----
        private static void TestImage()
        {
            Console.WriteLine("== image ==");
            using (var image = new Image(64, 48, 1))
            {
                Require(image.Width == 64 && image.Height == 48 && image.Channel == 1,
                        "크기/채널 64x48x1");
                Require(image.Stride == 64, "Stride == 64 (got " + image.Stride + ")");

                var pixels = new byte[image.Stride * image.Height];
                for (int i = 0; i < pixels.Length; ++i)
                    pixels[i] = (byte)(i % 251);
                image.CopyTo(pixels);
                var again = new byte[pixels.Length];
                image.CopyTo(again);
                bool stable = true;
                for (int i = 0; i < pixels.Length; ++i)
                    if (pixels[i] != again[i]) { stable = false; break; }
                Require(stable, "CopyTo 안정성");

                using var made = Image.FromBytes(64, 48, 1, pixels);
                var back = new byte[pixels.Length];
                made.CopyTo(back);
                bool roundTrip = true;
                for (int i = 0; i < pixels.Length; ++i)
                    if (pixels[i] != back[i]) { roundTrip = false; break; }
                Require(roundTrip, "FromBytes/ToBytes 라운드트립");
                Require(made.Width == 64 && made.Height == 48, "FromBytes 크기");

                using var resized = image.Resize(32, 24, ResizeInterpolation.Bilinear);
                Require(resized.Width == 32 && resized.Height == 24,
                        "Resize -> " + resized.Width + "x" + resized.Height);
                using var nearest = image.Resize(32, 24, ResizeInterpolation.Nearest);
                Require(nearest.Width == 32 && nearest.Height == 24, "Resize nearest");

                using var cropped = image.Crop(4, 4, 16, 16);
                Require(cropped.Width == 16 && cropped.Height == 16,
                        "Crop -> " + cropped.Width + "x" + cropped.Height);
            }

            try
            {
                using var image = new Image(64, 48, 1);
                image.Crop(60, 60, 32, 32);
                Require(false, "Crop 범위 초과는 예외");
            }
            catch (ArgumentException ex)
            {
                Require(true, "Crop 범위 초과 -> ArgumentException: " + ex.Message);
            }
        }

        // ---- 옵션 1:1 라운드트립 ----
        private static void TestOptions()
        {
            Console.WriteLine("== gradient_match_options 1:1 ==");
            var options = new GradientMatchOptions
            {
                PyramidLevels = 4,
                RotationMinDegrees = -15.0,
                RotationMaxDegrees = 15.0,
                RotationStepDegrees = 1.0,
                MinimumScore = 0.66,
                GradientThreshold = 9.0,
                MaximumFeatures = 256,
                CandidateCount = 48,
                RefinePositionRadius = 3,
                RefineAngleSteps = 2,
                EdgeCountThreshold = 5,
                DirectRefine = true,
                MaxMatches = 5,
                NmsRadius = 40,
                NmsAngleDegrees = 12.5,
            };
            using var matcher = new GradientMatcher(options);
            var loaded = matcher.Options;
            Require(loaded.PyramidLevels == 4, "PyramidLevels == 4 (got " + loaded.PyramidLevels + ")");
            Require(loaded.RotationMinDegrees == -15.0 && loaded.RotationMaxDegrees == 15.0
                    && loaded.RotationStepDegrees == 1.0, "회전 범위/스텝");
            Require(loaded.MinimumScore == 0.66 && loaded.GradientThreshold == 9.0, "임계값 2종");
            Require(loaded.MaximumFeatures == 256 && loaded.CandidateCount == 48, "특징/후보 상한");
            Require(loaded.RefinePositionRadius == 3 && loaded.RefineAngleSteps == 2, "refine 옵션 2종");
            Require(loaded.EdgeCountThreshold == 5, "edge_count_threshold");
            Require(loaded.DirectRefine, "direct_refine");
            Require(loaded.MaxMatches == 5 && loaded.NmsRadius == 40 && loaded.NmsAngleDegrees == 12.5,
                    "다중/NMS 옵션 3종");
            Require(!matcher.HasTemplate, "템플릿 없음 상태");
        }

        // ---- 예외 경로 ----
        private static void TestExceptions()
        {
            Console.WriteLine("== 예외 ==");
            using (var matcher = new GradientMatcher())
            {
                try
                {
                    using var source = new Image(64, 48, 1);
                    matcher.Match(source);
                    Require(false, "등록 전 Match 는 예외");
                }
                catch (InvalidOperationException ex)
                {
                    Require(true, "등록 전 Match -> InvalidOperationException: " + ex.Message);
                }
            }
            try
            {
                var bad = new GradientMatchOptions { PyramidLevels = 0 };
                using var matcher = new GradientMatcher(bad);
                Require(false, "pyramid_levels=0 은 예외");
            }
            catch (ArgumentException ex)
            {
                Require(true, "pyramid_levels=0 -> ArgumentException: " + ex.Message);
            }
        }

        // ---- 엔드투엔드 매칭 ----
        private static void TestMatching()
        {
            Console.WriteLine("== match ==");
            var model = Pattern();
            var options = new GradientMatchOptions
            {
                PyramidLevels = 3,
                RotationMinDegrees = -45.0,
                RotationMaxDegrees = 45.0,
                RotationStepDegrees = 5.0,
                MinimumScore = 0.65,
            };
            using var matcher = new GradientMatcher(options);
            matcher.SetTemplate(model);
            Require(matcher.HasTemplate, "SetTemplate 후 HasTemplate");

            var placements = new (double x, double y, double angle)[]
            {
                (54.0, 49.0, 30.0),
                (42.0, 39.0, -35.0),
                (33.0, 31.0, 0.0),
                (62.0, 52.0, 45.0),
                (42.0, 45.0, -45.0),
            };
            foreach (var p in placements)
            {
                using var scene = Scene(model, p.x, p.y, p.angle);
                var results = matcher.Match(scene);
                Require(results.Length >= 1, "매치 " + results.Length + "건 @(" + p.x + "," + p.y + ")");
                if (results.Length >= 1)
                    CheckLocation(results[0], p.x, p.y, p.angle, "placement(" + p.x + "," + p.y + ")");
            }

            using (var blank = new Image(96, 88, 1))
                Require(matcher.Match(blank).Length == 0, "빈 영상은 매치 없음");

            // 네이티브 test_multi_object 와 같은 구성: 네 개의 오브젝트를 한 프레임에
            // 그리고 전부 리턴받는다. NMS 의 동작을 C# 경로에서도 한 번 더 본다.
            var board = new Image(96, 88, 1);
            var boardPixels = new byte[board.Stride * board.Height];
            var objects = new (double x, double y, double angle)[]
            {
                (24.0, 24.0, 0.0), (72.0, 24.0, 45.0),
                (24.0, 64.0, -30.0), (72.0, 64.0, 90.0),
            };
            foreach (var o in objects)
            {
                using var piece = Scene(model, o.x, o.y, o.angle);
                var piecePixels = new byte[piece.Stride * piece.Height];
                piece.CopyTo(piecePixels);
                for (int i = 0; i < boardPixels.Length; ++i)
                    if (piecePixels[i] > boardPixels[i]) boardPixels[i] = piecePixels[i];
            }
            // 합성한 픽셀을 이미지로 되돌린다. CopyTo 는 읽기 전용이라
            // 여기에 쓰면 빈 이미지(전부 0)로 덮어쓴다.
            board.Dispose();
            board = Image.FromBytes(96, 88, 1, boardPixels);

            var multiOptions = new GradientMatchOptions();
            using var multi = new GradientMatcher(multiOptions);
            multi.SetTemplate(model);
            var found = multi.Match(board);
            Console.WriteLine("  multi object: " + found.Length + "건 리턴");
            Require(found.Length == 4, "네 오브젝트 전부 리턴 (got " + found.Length + ")");
            for (int i = 0; i < found.Length; ++i)
                if (i > 0)
                    Require(found[i - 1].Score >= found[i].Score, "점수 내림차순 정렬");
            foreach (var o in objects)
            {
                bool hit = false;
                foreach (var m in found)
                {
                    double apart = Math.Abs(m.AngleDegrees - o.angle);
                    double wrapped = apart > 180.0 ? 360.0 - apart : apart;
                    if (Math.Sqrt((m.X - o.x) * (m.X - o.x) + (m.Y - o.y) * (m.Y - o.y)) <= 2.0
                        && wrapped <= 5.0)
                        hit = true;
                }
                Require(hit, "오브젝트 (" + o.x + "," + o.y + ") 검출");
            }
            board.Dispose();
        }

        // ---- 저장/불러오기 ----
        private static void TestSerialisation()
        {
            Console.WriteLine("== save/load ==");
            var path = Path.Combine(Path.GetTempPath(), "vf_csharp_tests.bin");
            try
            {
                var model = Pattern();
                var options = new GradientMatchOptions
                {
                    PyramidLevels = 3,
                    RotationMinDegrees = -45.0,
                    RotationMaxDegrees = 45.0,
                    RotationStepDegrees = 5.0,
                    MinimumScore = 0.65,
                    CandidateCount = 24,
                    DirectRefine = true,
                };
                var scene = Scene(model, 54.0, 49.0, 30.0);

                using (var original = new GradientMatcher(options))
                {
                    original.SetTemplate(model);
                    var expected = original.Match(scene);
                    Require(expected.Length >= 1, "저장 전 매치");
                    original.Save(path);
                    Require(File.Exists(path), "파일 생성 (" + new FileInfo(path).Length + " bytes)");

                    using var restored = new GradientMatcher();
                    restored.Load(path);
                    Require(restored.HasTemplate, "Load 후 템플릿 복원");
                    var loadedOptions = restored.Options;
                    Require(loadedOptions.PyramidLevels == 3 && loadedOptions.CandidateCount == 24
                            && loadedOptions.DirectRefine && loadedOptions.MinimumScore == 0.65,
                            "Load 후 옵션 복원");
                    var actual = restored.Match(scene);
                    Require(actual.Length == expected.Length, "결과 개수 동일");
                    if (actual.Length >= 1 && expected.Length >= 1)
                    {
                        Require(actual[0].X == expected[0].X && actual[0].Y == expected[0].Y
                                && actual[0].AngleDegrees == expected[0].AngleDegrees
                                && actual[0].Score == expected[0].Score,
                                "Load 후 매치 결과 완전 동일 (score=" + actual[0].Score + ")");
                    }
                }

                using (var restored = new GradientMatcher())
                {
                    try
                    {
                        restored.Load(Path.Combine(Path.GetTempPath(), "vf_missing.bin"));
                        Require(false, "없는 파일 Load 는 예외");
                    }
                    catch (IOException ex)
                    {
                        Require(true, "없는 파일 Load -> IOException: " + ex.Message);
                    }
                }
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
            }
        }

        private static void TestChamfer()
        {
            Console.WriteLine("== chamfer ==");
            using var model = Pattern();
            using var matcher = new ChamferMatcher();
            matcher.SetTemplate(model);
            Require(matcher.HasTemplate, "챔퍼 SetTemplate 후 HasTemplate");

            var options = matcher.Options;
            Require(Math.Abs(options.MaximumDistance - 4.0) < 1e-9, "챔퍼 기본 옵션 반영");
            Require(options.MaximumPoints == 1024, "챔퍼 기본 옵션 최대 점 수");

            using (var scene = Scene(model, 40.0, 30.0, 0.0))
            {
                var matches = matcher.Match(scene);
                Require(matches.Length >= 1, "챔퍼 0° 검출 " + matches.Length + "건");
                if (matches.Length >= 1)
                {
                    Require(Math.Abs(matches[0].X - 40.0) <= 2.0
                         && Math.Abs(matches[0].Y - 30.0) <= 2.0, "챔퍼 위치 오차 2px 이내");
                    Require(matches[0].Score >= 0.7, "챔퍼 점수 0.7 이상");
                    Console.WriteLine("chamfer: (" + matches[0].X + "," + matches[0].Y
                        + ") angle=" + matches[0].AngleDegrees
                        + " score=" + matches[0].Score.ToString("F4"));
                }
            }

            using (var scene = Scene(model, 60.0, 50.0, 30.0))
            {
                var matches = matcher.Match(scene);
                Require(matches.Length >= 1, "챔퍼 30° 검출");
                if (matches.Length >= 1)
                    Require(Math.Abs(matches[0].AngleDegrees - 30.0)
                                <= options.RotationStepDegrees + 1e-9, "챔퍼 각도 30°");
            }

            using (var blank = new Image(64, 64, 1))
                Require(matcher.Match(blank).Length == 0, "챔퍼 엣지 없는 영상은 빈 결과");

            try
            {
                matcher.Match(null);
                Require(false, "챔퍼 널 인자는 예외");
            }
            catch (ArgumentNullException)
            {
                Require(true, "챔퍼 널 인자 ArgumentNull 예외");
            }

            matcher.ClearTemplate();
            Require(!matcher.HasTemplate, "챔퍼 ClearTemplate");
            Console.WriteLine("chamfer: 완료");
        }

        private static int Main()
        {
            Console.WriteLine("C# wrapper tests");
            try
            {
                TestImage();
                TestOptions();
                TestExceptions();
                TestMatching();
                TestSerialisation();
                TestChamfer();
            }
            catch (Exception error)
            {
                failures++;
                Console.WriteLine("FAIL  처리되지 않은 예외: " + error);
            }
            Console.WriteLine();
            Console.WriteLine(checks + " checks, " + failures + " failures");
            Console.WriteLine(failures == 0 ? "ALL PASS" : "FAILED");
            return failures == 0 ? 0 : 1;
        }
    }
}
