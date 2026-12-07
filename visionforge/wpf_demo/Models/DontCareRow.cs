namespace VisionForgeDemo.Models
{
    // 무시 영역(don't care) 박스 한 개. 좌표는 크롭된 템플릿 픽셀이다.
    // View 는 이 값만 바인딩한다.
    public sealed class DontCareRow
    {
        public DontCareRow(int x, int y, int width, int height, int index)
        {
            X = x;
            Y = y;
            Width = width;
            Height = height;
            Label = index + ": " + x + "," + y + " " + width + "x" + height;
        }

        public int X { get; }
        public int Y { get; }
        public int Width { get; }
        public int Height { get; }
        public string Label { get; }
    }
}