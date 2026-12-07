using System.Windows;
using System.Windows.Media;
using VisionForge;

namespace VisionForgeDemo.Models
{
    // ListView 한 행이자 오버레이 한 개. 표시 문자열과 PathGeometry 를 미리
    // 만들어 두면 View 는 XAML 바인딩만 한다 (코드 비하인드에 그림 로직 없음).
    public sealed class MatchResultRow
    {
        public MatchResultRow(GradientMatchResult match)
        {
            Match = match;
            Center = match.X.ToString("0.0") + ", " + match.Y.ToString("0.0");
            Angle = match.AngleDegrees.ToString("0.0") + "\u00b0";
            Score = match.Score.ToString("0.0000");
            Corners = "TL(" + match.TopLeft.X.ToString("0") + "," + match.TopLeft.Y.ToString("0") +
                      ") BR(" + match.BottomRight.X.ToString("0") + "," + match.BottomRight.Y.ToString("0") + ")";

            // 네 개 모서리로 닫힌 도형. 회전을 그대로 반영하므로 AABB 가 아니다.
            var figure = new PathFigure
            {
                StartPoint = new Point(match.TopLeft.X, match.TopLeft.Y),
                IsClosed = true,
            };
            figure.Segments.Add(new LineSegment(new Point(match.TopRight.X, match.TopRight.Y), true));
            figure.Segments.Add(new LineSegment(new Point(match.BottomRight.X, match.BottomRight.Y), true));
            figure.Segments.Add(new LineSegment(new Point(match.BottomLeft.X, match.BottomLeft.Y), true));
            Geometry = new PathGeometry(new[] { figure });
            Geometry.Freeze();

            CenterX = match.X - 3.5;
            CenterY = match.Y - 3.5;
            LabelX = match.TopLeft.X;
            LabelY = match.TopLeft.Y - 18;

            // 코너 마커(6x6)의 좌상단 — 코너 점의 중앙에 오게 미리 반 크기를 뺀다.
            TlX = match.TopLeft.X - 3;    TlY = match.TopLeft.Y - 3;
            TrX = match.TopRight.X - 3;   TrY = match.TopRight.Y - 3;
            BrX = match.BottomRight.X - 3; BrY = match.BottomRight.Y - 3;
            BlX = match.BottomLeft.X - 3;  BlY = match.BottomLeft.Y - 3;
        }

        public GradientMatchResult Match { get; private set; }
        public string Center { get; private set; }
        public string Angle { get; private set; }
        public string Score { get; private set; }
        public string Corners { get; private set; }

        public Geometry Geometry { get; private set; }
        public double CenterX { get; private set; }
        public double CenterY { get; private set; }
        public double LabelX { get; private set; }
        public double LabelY { get; private set; }
        public double TlX { get; private set; }
        public double TlY { get; private set; }
        public double TrX { get; private set; }
        public double TrY { get; private set; }
        public double BrX { get; private set; }
        public double BrY { get; private set; }
        public double BlX { get; private set; }
        public double BlY { get; private set; }
    }
}
