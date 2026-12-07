using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VisionForge;

namespace VisionForgeDemo.Services
{
    // 챔퍼 매칭 데모 서비스. 소스/회전 ROI 크롭/미리보기 수명은 그라디언트
    // 서비스와 같은 방식이고, 차이는 매처가 ChamferMatcher 라는 것과 템플릿
    // 파일 저장/로드가 없다는 것(크롭본을 메모리에 두고 옵션 교체 때 재등록).
    public sealed class ChamferMatcherService : IChamferMatcherService, IDisposable
    {
        private VisionForge.Image _source;
        private BitmapSource _sourceBitmap;
        private VisionForge.Image _pendingTemplate;   // ROI 로 자른 상태(등록 전)
        private VisionForge.Image _template;          // 등록에 성공한 템플릿
        private uint[] _pendingDontCare;              // 무시 영역 박스(템플릿 좌표계)
        private BitmapSource _templatePreview;        // 회전 보정 크롭 미리보기
        private BitmapSource _pendingBitmap;          // 같은 크롭의 원본(무시영역 칠용)
        private ChamferMatcher _matcher;
        private ChamferMatchOptions _options;

        public ChamferMatcherService()
        {
            // 챔퍼는 아직 검증된 권장 구성이 없으므로 네이티브
            // chamfer_match_options 기본값(측정 전까지)을 그대로 쓴다.
            _options = new ChamferMatchOptions();
            _matcher = new ChamferMatcher(_options);
        }

        public event Action StateChanged;

        private void RaiseStateChanged()
        {
            StateChanged?.Invoke();
        }

        public BitmapSource SourceBitmap => _sourceBitmap;
        public int SourceWidth => _sourceBitmap?.PixelWidth ?? 0;
        public int SourceHeight => _sourceBitmap?.PixelHeight ?? 0;
        public bool HasSource => _source != null;
        public bool HasTemplate => _matcher.HasTemplate;
        public bool HasPendingTemplate => _pendingTemplate != null;
        public BitmapSource TemplatePreview => _templatePreview;
        public ChamferMatchOptions CurrentOptions => _options;

        public bool LoadImage(string path)
        {
            try
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.UriSource = new Uri(path, UriKind.Absolute);
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.EndInit();
                bitmap.Freeze();

                // 파일의 DPI 를 그대로 읽으면 WPF 는 픽셀이 아니라 DIP 로 그린다.
                // 300DPI 파일이면 1/3 크기로 그려 Image 프레임(픽셀 단위 바인딩) 안에
                // 가운데 정리되고, 화면에 보이는 위치와 마우스 좌표가 어긋나
                // 클릭·드래그가 전부 빗나간다. 96DPI 로 재생성해 픽셀 = DIP 를 만든다.
                BitmapSource display = bitmap;
                if (bitmap.DpiX != 96 || bitmap.DpiY != 96)
                    display = NormalizeDpi(bitmap);

                var converted = FromBitmap(display);
                _source?.Dispose();
                _source = converted;
                _sourceBitmap = display;

                _pendingTemplate?.Dispose();
                _pendingTemplate = null;
                _pendingBitmap = null;
                RaiseStateChanged();
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static BitmapSource NormalizeDpi(BitmapSource source)
        {
            var bgra = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
            var pixels = new byte[bgra.PixelWidth * bgra.PixelHeight * 4];
            bgra.CopyPixels(pixels, bgra.PixelWidth * 4, 0);
            var normalized = BitmapSource.Create(
                bgra.PixelWidth, bgra.PixelHeight, 96, 96,
                PixelFormats.Bgra32, null, pixels, bgra.PixelWidth * 4);
            normalized.Freeze();
            return normalized;
        }

        // 회전 사각형 ROI 를 소스에서 잘라 회전을 되돌린(축 정렬) 템플릿으로 만든다.
        // out = source(중심 + R(각도)·(u-w/2, v-h/2)) — 각도 0이면 크롭과 같다.
        public string SetTemplateRotated(double left, double top, double width, double height,
                                          double angleDegrees, uint[] dontCare)
        {
            if (_source == null)
                return "이미지를 먼저 열어 주세요";
            if (width < 8 || height < 8)
                return "영역이 너무 작습니다 (최소 8x8)";
            try
            {
                var w = (int)Math.Round(width);
                var h = (int)Math.Round(height);
                var rotated = RotateCrop(_sourceBitmap,
                    left + width / 2.0, top + height / 2.0, w, h, angleDegrees);

                var next = FromBitmap(rotated);
                _pendingTemplate?.Dispose();
                _pendingTemplate = next;
                _templatePreview = rotated;
                _pendingBitmap = rotated;
                _pendingDontCare = dontCare ?? Array.Empty<uint>();
                RaiseStateChanged();
                return null;
            }
            catch (Exception error)
            {
                return error.Message;
            }
        }

        // 바이리니어 샘플로 ROI 를 각도만큼 돌려 찍는다(가장자리는 클램프).
        private static BitmapSource RotateCrop(BitmapSource source,
            double cx, double cy, int w, int h, double angleDegrees)
        {
            var bgra = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
            var sw = bgra.PixelWidth;
            var sh = bgra.PixelHeight;
            var src = new byte[sw * sh * 4];
            bgra.CopyPixels(src, sw * 4, 0);

            var rad = angleDegrees * Math.PI / 180.0;
            var cos = Math.Cos(rad);
            var sin = Math.Sin(rad);
            var halfW = w / 2.0;
            var halfH = h / 2.0;
            var dst = new byte[w * h * 4];

            for (int v = 0; v < h; ++v)
            {
                var dy = v + 0.5 - halfH;
                for (int u = 0; u < w; ++u)
                {
                    var dx = u + 0.5 - halfW;
                    var px = cx + cos * dx - sin * dy;
                    var py = cy + sin * dx + cos * dy;
                    SampleBilinear(src, sw, sh, px, py,
                        dst, (v * w + u) * 4);
                }
            }

            var result = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgra32, null);
            result.WritePixels(new Int32Rect(0, 0, w, h), dst, w * 4, 0);
            result.Freeze();
            return result;
        }

        private static void SampleBilinear(byte[] src, int sw, int sh,
            double x, double y, byte[] dst, int dstOffset)
        {
            x = Math.Min(Math.Max(x, 0.0), sw - 1.001);
            y = Math.Min(Math.Max(y, 0.0), sh - 1.001);
            var x0 = (int)x;
            var y0 = (int)y;
            var x1 = Math.Min(x0 + 1, sw - 1);
            var y1 = Math.Min(y0 + 1, sh - 1);
            var fx = x - x0;
            var fy = y - y0;
            var stride = sw * 4;
            for (int c = 0; c < 4; ++c)
            {
                var top = src[y0 * stride + x0 * 4 + c] * (1 - fx) +
                          src[y0 * stride + x1 * 4 + c] * fx;
                var bottom = src[y1 * stride + x0 * 4 + c] * (1 - fx) +
                             src[y1 * stride + x1 * 4 + c] * fx;
                dst[dstOffset + c] = (byte)Math.Round(top * (1 - fy) + bottom * fy);
            }
        }

        public string ApplyTemplate()
        {
            if (_pendingTemplate == null)
                return "템플릿 영역이 지정되지 않았습니다";
            try
            {
                // 챔퍼 매처는 무시 영역을 인자로 받지 않는다 — 박스 안을 배경으로
                // 칠한 복사본을 등록해 엣지 추출에서 자연스럽게 제외시킨다.
                var painted = PaintDontCare(_pendingBitmap, _pendingDontCare);
                _template = FromBitmap(painted);
                _matcher.SetTemplate(_template);
                RaiseStateChanged();
                return null;
            }
            catch (Exception error)
            {
                return error.Message;
            }
        }

        public string ApplyOptions(ChamferMatchOptions next)
        {
            try
            {
                // 검증은 네이티브 validate_options 가 한다. 실패하면 매처를 바꾸지 않는다.
                var fresh = new ChamferMatcher(next);
                _matcher.Dispose();
                _matcher = fresh;
                _options = next;

                // 템플릿 파일이 없으므로 등록해 둔 크롭본으로 다시 채운다.
                var restored = false;
                if (_template != null)
                {
                    try
                    {
                        _matcher.SetTemplate(_template);
                        restored = _matcher.HasTemplate;
                    }
                    catch { restored = false; }
                }

                RaiseStateChanged();
                return restored ? null : "옵션 적용됨 (템플릿은 다시 등록해야 합니다)";
            }
            catch (Exception error)
            {
                return error.Message;
            }
        }

        public ChamferMatchResult[] Match(out string error)
        {
            error = null;
            if (_source == null) { error = "이미지를 먼저 열어 주세요"; return Array.Empty<ChamferMatchResult>(); }
            if (!_matcher.HasTemplate) { error = "템플릿을 먼저 등록해 주세요"; return Array.Empty<ChamferMatchResult>(); }
            try
            {
                return _matcher.Match(_source);
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return Array.Empty<ChamferMatchResult>();
            }
        }

        // 무시 영역 박스(x,y,w,h 4개씩) 안의 픽셀을 배경(0)으로 칠한다.
        // 칠해진 복사본은 엣지가 끊겨 chamfer 등록에서 후보로 오르지 않는다.
        private static BitmapSource PaintDontCare(BitmapSource source, uint[] boxes)
        {
            if (source == null || boxes == null || boxes.Length == 0)
                return source;
            var bgra = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
            var w = bgra.PixelWidth;
            var h = bgra.PixelHeight;
            var pixels = new byte[w * h * 4];
            bgra.CopyPixels(pixels, w * 4, 0);
            for (int i = 0; i + 3 < boxes.Length; i += 4)
            {
                int x0 = (int)boxes[i], y0 = (int)boxes[i + 1];
                int x1 = Math.Min(w, x0 + (int)boxes[i + 2]);
                int y1 = Math.Min(h, y0 + (int)boxes[i + 3]);
                x0 = Math.Max(0, x0);
                y0 = Math.Max(0, y0);
                for (int y = y0; y < y1; ++y)
                    for (int x = x0; x < x1; ++x)
                    {
                        int o = (y * w + x) * 4;
                        pixels[o] = pixels[o + 1] = pixels[o + 2] = pixels[o + 3] = 0;
                    }
            }
            var result = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgra32, null);
            result.WritePixels(new Int32Rect(0, 0, w, h), pixels, w * 4, 0);
            result.Freeze();
            return result;
        }

        public void Dispose()
        {
            _matcher?.Dispose();
            _template?.Dispose();
            if (!ReferenceEquals(_pendingTemplate, _template))
                _pendingTemplate?.Dispose();
            _source?.Dispose();
        }

        // 4채널(BGRA)로 읽는다: 네이티브는 앞 세 채널 평균을 명도로 쓴다.
        private static VisionForge.Image FromBitmap(BitmapSource bitmap)
        {
            var converted = new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0);
            var pixels = new byte[converted.PixelWidth * converted.PixelHeight * 4];
            converted.CopyPixels(pixels, converted.PixelWidth * 4, 0);
            return VisionForge.Image.FromBytes((uint)converted.PixelWidth,
                                               (uint)converted.PixelHeight, 4, pixels);
        }
    }
}