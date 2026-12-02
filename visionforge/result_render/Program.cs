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
                Console.WriteLine("usage: result_render <image> <output.png> <tx,ty,tw,th> [minimumScore]");
                Console.WriteLine("  예: result_render in.png out.png 710,363,120,120 0.55");
                return 2;
            }

            var inputPath = args[0];
            var outputPath = args[1];
            var parts = args[2].Split(',');
            if (parts.Length != 4)
            {
                Console.WriteLine("템플릿 영역은 tx,ty,tw,th 형식이어야 합니다");
                return 2;
            }
            var tx = uint.Parse(parts[0]);
            var ty = uint.Parse(parts[1]);
            var tw = uint.Parse(parts[2]);
            var th = uint.Parse(parts[3]);
            var minimumScore = args.Length > 3 ? double.Parse(args[3], CultureInfo.InvariantCulture) : 0.55;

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
            using var template = source.Crop(tx, ty, tw, th);

            var options = new ShapeMatchOptions
            {
                PyramidLevels = 3,
                RotationMinDegrees = -180.0,
                RotationMaxDegrees = 180.0,
                RotationStepDegrees = 5.0,
                MinimumScore = minimumScore,
                CandidateCount = 64,
                MaxMatches = 64,
                NmsAngleDegrees = 30.0,
                RefinePositionRadius = 3,
            };

            using var matcher = new ShapeMatcher(options);
            matcher.SetTemplate(template);
            var matches = matcher.Match(source);

            Console.WriteLine($"source: {source.Width}x{source.Height}");
            Console.WriteLine($"template: ({tx},{ty}) {tw}x{th}, minimum_score={minimumScore}");
            Console.WriteLine($"detected: {matches.Length}");

            currentInput = inputPath;
            minimumScoreText = minimumScore.ToString("0.00", CultureInfo.InvariantCulture);
            var visual = Render(bitmap, tx, ty, tw, th, matches);
            SavePng(visual, outputPath);

            foreach (var m in matches)
                Console.WriteLine($"   center=({m.X:0.0},{m.Y:0.0}) angle={m.AngleDegrees:0.0} score={m.Score:0.0000}");
            Console.WriteLine($"saved: {outputPath}");
            return 0;
        }

        private static BitmapSource Render(BitmapSource source, uint tx, uint ty,
                                           uint tw, uint th, ShapeMatchResult[] matches)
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
                    $"검출 {matches.Length}개  |  최소 점수 {minimumScoreText}  |  " +
                    $"회전 -180~180° (5° 간격)  |  NMS 반경 자동 / 각도 30°",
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
