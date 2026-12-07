using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VisionForge;

namespace VisionForgeRender
{
    // 검출 결과를 원본 이미지 위에 그려 PNG 로 저장한다.
    // WPF 의 RenderTargetBitmap 을 쓰므로 텍스트/선이 부드럽게 나온다.
    internal static class Program
    {
        private static int Main(string[] args)
        {
            if (args.Length < 3)
            {
                Console.WriteLine("usage: result_render <image> <output.png> <templateFile|tx,ty,tw,th> [minimumScore] [gradientThreshold]");
                Console.WriteLine("  예: result_render in.png out.png templates/pushpin_template.png 0.55 8");
                Console.WriteLine("      result_render in.png out.png 712,525,120,120 0.55");
                Console.WriteLine("  gradientThreshold: 픽셀 엣지 강도 임계 (기본 8.0, 높이면 강한 윤곽만 남는다)");
                return 2;
            }

            var inputPath = args[0];
            var outputPath = args[1];
            var minimumScore = args.Length > 3 ? double.Parse(args[3], CultureInfo.InvariantCulture) : 0.55;
            var gradientThreshold = args.Length > 4 ? double.Parse(args[4], CultureInfo.InvariantCulture) : 8.0;
            // 4 레벨이면 템플릿 120 → 15x15 (최소 5x5 제약 안착).
            var pyramidLevels = args.Length > 5 ? int.Parse(args[5], CultureInfo.InvariantCulture) : 3;
            // 슬라이딩 스텝: 코스 스캔을 N 픽셀마다 건너뛴다. 위치는 step^2 로 줄고,
            // 빠진 자리는 refine_position_radius 가 메운다 (step/2 <= radius 검증).
            var searchStep = args.Length > 6 ? int.Parse(args[6], CultureInfo.InvariantCulture) : 1;
            // direct_refine: 가장 굵은 레벨의 후보를 한 번에 최고해상도로 보낸다
            // (미들 refine 단계 생략). 빠르지만 위치 오차가 안 좁혀진다.
            var directRefine = args.Length > 7 && args[7] == "1";
            // refine 반경: 레벨이 깊을수록 코스 위치 오차가 커진다
            // (최대 2^(pyramid_levels-1) 최고해상도 픽셀). 기본 3.
            var refineRadius = args.Length > 8 ? int.Parse(args[8], CultureInfo.InvariantCulture) : 3;
            // (요약줄용) 반경 텍스트는 아래 Render 에서 채운다.
            // 엣지 사전필터: 상자의 엣지 픽셀이 이 개수 미만이면 스코어링
            // 전에 건너뛴다. 0 은 밀도 휴리스틱에 맡기고(우리 맵은 꺼짐),
            // 1 이상이면 사용자 요청이라 무조건 켠다.
            var edgeCount = args.Length > 9 ? int.Parse(args[9], CultureInfo.InvariantCulture) : 0;
            // 리파인 튜닝: 후보 수(리파인 대상이 곧 후보 수) 와 각도 보정 스텝.
            var candidateCount = args.Length > 10 ? int.Parse(args[10], CultureInfo.InvariantCulture) : 64;
            var refineAngleSteps = args.Length > 11 ? int.Parse(args[11], CultureInfo.InvariantCulture) : 1;
            // 각도 피라미드: 코스 스캔이 N개 건너뛰어 각도를 채점한다(1=전각도).
            var angleScanStep = args.Length > 12 ? int.Parse(args[12], CultureInfo.InvariantCulture) : 1;
            // don't-care 사각형: "x,y,w,h;x,y,w,h;..." (템플릿 좌표계)
            var dontCare = new System.Collections.Generic.List<uint>();
            if (args.Length > 13 && !string.IsNullOrWhiteSpace(args[13]))
            {
                foreach (var one in args[13].Split(';'))
                {
                    var q = one.Split(',');
                    if (q.Length != 4)
                        throw new ArgumentException("don't-care 는 x,y,w,h 형식: " + one);
                    foreach (var v in q)
                        dontCare.Add(uint.Parse(v, CultureInfo.InvariantCulture));
                }
            }

            // 병렬 스레드 수: 0 = 자동 (hardware_concurrency, 가용 단위 상한)
            var parallelThreads = args.Length > 14
                ? int.Parse(args[14], CultureInfo.InvariantCulture) : 0;

            // 3 번째 인자: 쉼표가 있으면 원본 안의 영역, 없으면 별도 템플릿 파일.
            // 하나의 템플릿을 여러 이미지에 공통 적용하려면 파일 경로를 쓴다.
            uint tx = 0, ty = 0, tw = 0, th = 0;
            VisionForge.Image templateImage = null;
            var regionOrFile = args[2];
            if (regionOrFile.Contains(","))
            {
                var parts = regionOrFile.Split(',');
                if (parts.Length != 4)
                {
                    Console.WriteLine("템플릿 영역은 tx,ty,tw,th 형식이어야 합니다");
                    return 2;
                }
                tx = uint.Parse(parts[0]);
                ty = uint.Parse(parts[1]);
                tw = uint.Parse(parts[2]);
                th = uint.Parse(parts[3]);
            }
            else
            {
                if (!File.Exists(regionOrFile))
                {
                    Console.WriteLine($"템플릿 파일을 찾을 수 없습니다: {regionOrFile}");
                    return 2;
                }
                var tplBitmap = new BitmapImage();
                tplBitmap.BeginInit();
                tplBitmap.UriSource = new Uri(Path.GetFullPath(regionOrFile), UriKind.Absolute);
                tplBitmap.CacheOption = BitmapCacheOption.OnLoad;
                tplBitmap.EndInit();
                tplBitmap.Freeze();
                var tplConverted = new FormatConvertedBitmap(tplBitmap, PixelFormats.Bgra32, null, 0);
                var tplPixels = new byte[tplConverted.PixelWidth * tplConverted.PixelHeight * 4];
                tplConverted.CopyPixels(tplPixels, tplConverted.PixelWidth * 4, 0);
                templateImage = VisionForge.Image.FromBytes((uint)tplConverted.PixelWidth,
                                                            (uint)tplConverted.PixelHeight, 4, tplPixels);
                Console.WriteLine($"template file: {Path.GetFileName(regionOrFile)} " +
                                  $"{tplConverted.PixelWidth}x{tplConverted.PixelHeight}");
            }

            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.UriSource = new Uri(inputPath, UriKind.Absolute);
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.EndInit();
            bitmap.Freeze();

            // 네이티브 는 4채널을 앞 세 채널 평균으로 명도를 쓴다.
            var converted = new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0);
            var pixels = new byte[converted.PixelWidth * converted.PixelHeight * 4];
            converted.CopyPixels(pixels, converted.PixelWidth * 4, 0);

            using var source = VisionForge.Image.FromBytes((uint)converted.PixelWidth,
                                                           (uint)converted.PixelHeight, 4, pixels);
            if (templateImage == null)
                templateImage = source.Crop(tx, ty, tw, th);
            using var template = templateImage;

            var options = new GradientMatchOptions
            {
                PyramidLevels = (uint)pyramidLevels,
                SearchStep = (uint)searchStep,
                EdgeCountThreshold = (uint)edgeCount,
                DirectRefine = directRefine,
                RotationMinDegrees = -180.0,
                RotationMaxDegrees = 180.0,
                RotationStepDegrees = 5.0,
                MinimumScore = minimumScore,
                GradientThreshold = gradientThreshold,
                CandidateCount = (uint)candidateCount,
                RefineAngleSteps = (uint)refineAngleSteps,
                AngleScanStep = (uint)angleScanStep,
                MaxMatches = 64,
                NmsAngleDegrees = 30.0,
                RefinePositionRadius = (uint)refineRadius,
                ParallelThreads = (uint)parallelThreads,
            };

            using var matcher = new GradientMatcher(options);
            var templateClock = System.Diagnostics.Stopwatch.StartNew();
            matcher.SetTemplate(template, dontCare.Count > 0 ? dontCare.ToArray() : null);
            templateClock.Stop();

            var matches = Array.Empty<GradientMatchResult>();
            double matchMs = 0.0;
            // 최초 1회는 페이지/캐시 워밍업이므로 빼고 평균을 낸다.
            const int runs = 3;
            for (int i = 0; i < runs; ++i)
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                matches = matcher.Match(source);
                clock.Stop();
                if (i > 0)
                    matchMs += clock.Elapsed.TotalMilliseconds;
            }
            matchMs /= (runs - 1);

            Console.WriteLine($"source: {source.Width}x{source.Height}");
            Console.WriteLine(templateImage != null && regionOrFile.Contains(",")
                ? $"template: ({tx},{ty}) {tw}x{th}, minimum_score={minimumScore}"
                : $"template: file, minimum_score={minimumScore}");
            Console.WriteLine($"detected: {matches.Length}");
            Console.WriteLine($"gradient_threshold={gradientThreshold} pyramid_levels={pyramidLevels} "
                            + $"search_step={searchStep} direct_refine={directRefine}");
            Console.WriteLine($"set_template: {templateClock.Elapsed.TotalMilliseconds:0.00} ms, "
                            + $"match avg: {matchMs:0.00} ms ({runs - 1}회 평균, 1회 워밍업 제외)");

            currentInput = inputPath;
            minimumScoreText = minimumScore.ToString("0.00", CultureInfo.InvariantCulture);
            matchText = matchMs.ToString("0.00", CultureInfo.InvariantCulture);
            templateText = templateClock.Elapsed.TotalMilliseconds.ToString("0.00", CultureInfo.InvariantCulture);
            gradientText = gradientThreshold.ToString("0.#", CultureInfo.InvariantCulture);
            levelText = pyramidLevels.ToString(CultureInfo.InvariantCulture);
            stepText = searchStep.ToString(CultureInfo.InvariantCulture);
            edgeFilterText = edgeCount <= 0 ? "자동" : edgeCount.ToString(CultureInfo.InvariantCulture);
            candText = candidateCount.ToString(CultureInfo.InvariantCulture);
            angleStepText = refineAngleSteps.ToString(CultureInfo.InvariantCulture);
            angleScanText = angleScanStep.ToString(CultureInfo.InvariantCulture);
            threadText = parallelThreads <= 0 ? "자동"
                       : parallelThreads.ToString(CultureInfo.InvariantCulture);
            var visual = Render(bitmap, tx, ty, tw, th, matches);
            SavePng(visual, outputPath);

            foreach (var m in matches)
                Console.WriteLine($"   center=({m.X:0.0},{m.Y:0.0}) angle={m.AngleDegrees:0.0} score={m.Score:0.0000}");
            Console.WriteLine($"saved: {outputPath}");
            return 0;
        }

        private static BitmapSource Render(BitmapSource source, uint tx, uint ty,
                                           uint tw, uint th, GradientMatchResult[] matches)
        {
            double w = source.PixelWidth;
            double h = source.PixelHeight;
            const double margin = 96;   // 상단: 요약 줄
            const double bar = 26;      // 하단: 범례

            var drawing = new DrawingVisual();
            using (var dc = drawing.RenderOpen())
            {
                dc.DrawImage(source, new Rect(0, 0, w, h));

                // 템플릿 영역 (청록, 점선)
                var templatePen = new Pen(new SolidColorBrush(Color.FromRgb(0x00, 0xD0, 0xFF)), 2)
                {
                    DashStyle = DashStyles.Dash,
                };
                dc.DrawRectangle(null, templatePen, new Rect(tx, ty, tw, th));
                dc.DrawText(Text("템플릿", 11, Brushes.White),
                    new Point(tx, Math.Max(0, ty - 16)));

                // 검출 박스: 네 모서리를 그대로 이은 회전 사각형
                var boxPen = new Pen(new SolidColorBrush(Color.FromRgb(0xFF, 0x30, 0x30)), 3);
                var dotBrush = new SolidColorBrush(Color.FromRgb(0xFF, 0xD0, 0x00));
                var indexBrush = new SolidColorBrush(Color.FromRgb(0x00, 0x90, 0xFF));
                var dotPen = new Pen(Brushes.Black, 1);
                int index = 1;

                foreach (var m in matches)
                {
                    var points = new Point[]
                    {
                        new Point(m.TopLeft.X, m.TopLeft.Y),
                        new Point(m.TopRight.X, m.TopRight.Y),
                        new Point(m.BottomRight.X, m.BottomRight.Y),
                        new Point(m.BottomLeft.X, m.BottomLeft.Y),
                        new Point(m.TopLeft.X, m.TopLeft.Y),
                    };
                    var geometry = new StreamGeometry();
                    using (var gc = geometry.Open())
                    {
                        gc.BeginFigure(points[0], false, true);
                        for (int i = 1; i < points.Length; ++i)
                            gc.LineTo(points[i], true, false);
                    }
                    geometry.Freeze();
                    dc.DrawGeometry(null, boxPen, geometry);

                    // 중심점
                    dc.DrawEllipse(dotBrush, dotPen, new Point(m.X, m.Y), 4, 4);

                    // 번호
                    var badge = new EllipseGeometry(new Point(m.TopLeft.X + 9, m.TopLeft.Y - 9), 9, 9);
                    dc.DrawGeometry(indexBrush, dotPen, badge);
                    var number = Text(index.ToString(), 11, Brushes.White);
                    var origin = new Point(m.TopLeft.X + 9 - number.Width / 2,
                                           m.TopLeft.Y - 9 - number.Height / 2);
                    dc.DrawText(number, origin);

                    // 점수 라벨
                    var label = Text(m.Score.ToString("0.0000"), 12, Brushes.White);
                    var labelRect = new Rect(m.TopLeft.X, m.TopLeft.Y + 4,
                                             label.Width + 8, label.Height + 4);
                    dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(0xD0, 0, 0, 0)), null, labelRect);
                    dc.DrawText(label, new Point(labelRect.X + 4, labelRect.Y + 2));
                    index++;
                }

                // 상단 요약
                var summary = Text(
                    $"검출 {matches.Length}개  |  검출 시간 {matchText} ms  |  " +
                    $"템플릿 등록 {templateText} ms  |  최소 점수 {minimumScoreText}  |  " +
                    $"레벨 {levelText}  |  엣지강도 {gradientText}  |  스텝 {stepText}  |  후보 {candText}  |  각도보정 {angleStepText}  |  각도피라미드 {angleScanText}  |  스레드 {threadText}  |  회전 -180~180° (5° 간격)",
                    15, Brushes.White);
                dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(0xC0, 0, 0, 0)), null,
                                 new Rect(0, 0, w, margin));
                dc.DrawText(summary, new Point(10, 8));
                var title = Text(Path.GetFileName(currentInput), 13,
                                 new SolidColorBrush(Color.FromRgb(0xFF, 0xD0, 0x00)));
                dc.DrawText(title, new Point(10, 34));

                // 하단 범례
                dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(0xC0, 0, 0, 0)), null,
                                 new Rect(0, h, w, bar));
                var legend = Text(
                    "빨간 사각형 = 검출 박스(회전 반영)   노란 점 = 중심   파란 번호 = 검출 순서(점수 내림차순)   청록 점선 = 템플릿 영역",
                    12, Brushes.White);
                dc.DrawText(legend, new Point(10, h + 5));
            }

            var target = new RenderTargetBitmap((int)w, (int)(h + margin + bar), 96, 96,
                                                PixelFormats.Pbgra32);
            target.Render(drawing);
            target.Freeze();
            return target;
        }

        private static string minimumScoreText = "0.55";
        private static string matchText = "0.00";
        private static string templateText = "0.00";
        private static string gradientText = "8.0";
        private static string levelText = "3";
        private static string stepText = "1";
        private static string edgeFilterText = "자동";
        private static string candText = "64";
        private static string angleStepText = "1";
        private static string angleScanText = "1";
        private static string threadText = "자동";
        private static string currentInput = "";

        private static FormattedText Text(string value, double size, Brush brush)
        {
            // DrawingContext.DrawText 는 FormattedText 를 받는다. TextBlock 은
            // 시각 트리에 붙여야 하므로 RenderTargetBitmap 경로에서는 못 쓴다.
            return new FormattedText(value, CultureInfo.CurrentCulture,
                                     FlowDirection.LeftToRight,
                                     new Typeface(new FontFamily("Consolas, Segoe UI"),
                                                  FontStyles.Normal, FontWeights.Bold,
                                                  FontStretches.Normal),
                                     size, brush, 1.0);
        }

        private static void SavePng(BitmapSource source, string path)
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(source));
            using var stream = File.Create(path);
            encoder.Save(stream);
        }
    }
}
