using System.Windows;
using System.Windows.Media;
using VisionForge;

namespace VisionForgeDemo.Models
{
    // ListView 한 행이자 오버레이 한 개. 표시 문자열과 PathGeometry 를 미리
    // 만들어 두면 View 는 XAML 바인딩만 한다 (코드 비하인드에 그림 로직 없음).
    public sealed class MatchResultRow
    {
        public MatchResultRow(GradientMatchResult match) : this(
            match.X, match.Y, match.AngleDegrees, match.Score,
            match.TopLeft.X, match.TopLeft.Y, match.TopRight.X, match.TopRight.Y,
            match.BottomLeft.X, match.BottomLeft.Y, match.BottomRight.X, match.BottomRight.Y)
        {
            Match = match;
        }

        // 챔퍼 결과 — 원시 좌표만 다르고 표시 형식(문자열·도형)은 완전히 같다.
        public MatchResultRow(ChamferMatchResult match) : this(
            match.X, match.Y, match.AngleDegrees, match.Score,
            match.TopLeft.X, match.TopLeft.Y, match.TopRight.X, match.TopRight.Y,
            match.BottomLeft.X, match.BottomLeft.Y, match.BottomRight.X, match.BottomRight.Y)
        {
            ChamferMatch = match;
        }

        private MatchResultRow(double x, double y, double angleDegrees, double score,
            double tlX, double tlY, double trX, double trY,
            double blX, double blY, double brX, double brY)
        {
            Center = x.ToString("0.0") + ", " + y.ToString("0.0");
            Angle = angleDegrees.ToString("0.0") + "\u00b0";
            Score = score.ToString("0.0000");
            Corners = "TL(" + tlX.ToString("0") + "," + tlY.ToString("0") +
                      ") BR(" + brX.ToString("0") + "," + brY.ToString("0") + ")";

            // 네 개 모서리로 닫힌 도형. 회전을 그대로 반영하므로 AABB 가 아니다.
            var figure = new PathFigure
            {
                StartPoint = new Point(tlX, tlY),
                IsClosed = true,
            };
            figure.Segments.Add(new LineSegment(new Point(trX, trY), true));
            figure.Segments.Add(new LineSegment(new Point(brX, brY), true));
            figure.Segments.Add(new LineSegment(new Point(blX, blY), true));
            Geometry = new PathGeometry(new[] { figure });
            Geometry.Freeze();

            CenterX = x - 3.5;
            CenterY = y - 3.5;
            LabelX = tlX;
            LabelY = tlY - 18;

            // 코너 마커(6x6)의 좌상단 — 코너 점의 중앙에 오게 미리 반 크기를 뺀다.
            TlX = tlX - 3;    TlY = tlY - 3;
            TrX = trX - 3;    TrY = trY - 3;
            BrX = brX - 3;    BrY = brY - 3;
            BlX = blX - 3;    BlY = blY - 3;
        }

        // 그라디언트 결과 본문 — 챔퍼 행에서는 null(뷰는 표시 필드만 쓴다).
        public GradientMatchResult Match { get; private set; }
        // 챔퍼 결과 본문 — 그라디언트 행에서는 null.
        public ChamferMatchResult ChamferMatch { get; private set; }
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
