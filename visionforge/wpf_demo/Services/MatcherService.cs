using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VisionForge;

namespace VisionForgeDemo.Services
{
    public sealed class MatcherService : IMatcherService, IDisposable
    {
        private VisionForge.Image _source;
        private BitmapSource _sourceBitmap;
        private VisionForge.Image _pendingTemplate;   // ROI 로 자른 상태(등록 전)
        private VisionForge.Image _template;          // 등록에 성공한 템플릿
        private uint[] _pendingDontCare;              // 무시 영역 박스(템플릿 좌표계)
        private uint[] _templateDontCare;             // 등록 성공본 — 옵션 재적용 시 복원
        private BitmapSource _templatePreview;        // 회전 보정 크롭 미리보기
        private GradientMatcher _matcher;
        private GradientMatchOptions _options;
        private string _templatePath;                 // 마지막 저장/로드 경로

        public MatcherService()
        {
            // 네이티브 기본값은 다중 검출에서 재현율이 낮다(15개 중 1~3개).
            // 핀 15/15 검출로 검증한 권장 구성을 기본값으로 심는다
            // (result_render 권장 인자와 동일: 검증 구성의 minScore 0.55, th 12,
            //  level 4, step 2, dr 0, rad 1, edge 0, cand 64, aStep 2, aScan 4).
            _options = new GradientMatchOptions
            {
                PyramidLevels = 4,
                SearchStep = 2,
                EdgeCountThreshold = 0,
                DirectRefine = false,
                RotationMinDegrees = -180.0,
                RotationMaxDegrees = 180.0,
                RotationStepDegrees = 5.0,
                MinimumScore = 0.55,
                GradientThreshold = 12,
                CandidateCount = 64,
                RefineAngleSteps = 2,
                AngleScanStep = 4,
                                    MaxMatches = 64,
                    // 위치 NMS: 같은 위치 중복(0°/180° 중첩 박스)을 각도 무관 제거.
                    PositionNms = true,
                    PositionNmsRadius = 32,
                NmsAngleDegrees = 30.0,
                RefinePositionRadius = 1,
            };
            _matcher = new GradientMatcher(_options);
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
        public GradientMatchOptions CurrentOptions => _options;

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
                _matcher.SetTemplate(_pendingTemplate,
                    _pendingDontCare != null && _pendingDontCare.Length > 0
                        ? _pendingDontCare : null);
                // _pendingTemplate 를 그대로 둔다: 옵션 교체 후 재등록에 쓴다.
                _template = _pendingTemplate;
                _templateDontCare = _pendingDontCare;
                RaiseStateChanged();
                return null;
            }
            catch (Exception error)
            {
                return error.Message;
            }
        }

        public string ApplyOptions(GradientMatchOptions next)
        {
            try
            {
                // 검증은 네이티브 validate_options 가 한다. 실패하면 매처를 바꾸지 않는다.
                var fresh = new GradientMatcher(next);
                _matcher.Dispose();
                _matcher = fresh;
                _options = next;

                // 템플릿 복원: 파일이 있으면 파일에서, 아니면 크롭해 둔 것으로.
                var restored = false;
                if (!string.IsNullOrEmpty(_templatePath) && File.Exists(_templatePath))
                {
                    try { _matcher.Load(_templatePath); restored = _matcher.HasTemplate; }
                    catch { restored = false; }
                }
                if (!restored && _template != null)
                {
                    try
                    {
                        _matcher.SetTemplate(_template,
                            _templateDontCare != null && _templateDontCare.Length > 0
                                ? _templateDontCare : null);
                        restored = _matcher.HasTemplate;
                    }
                    catch { restored = false; }
                }

                // Load() 는 파일의 옵션까지 되살려 방금 만든 fresh 의 옵션을
                // 덮어쓴다(최대 검출수 등이 파일 값으로 되돌아간다). 복원 뒤에
                // 사용자가 적용한 옵션을 한 번 더 넣는다.
                _matcher.Options = next;

                RaiseStateChanged();
                return restored ? null : "옵션 적용됨 (템플릿은 다시 등록해야 합니다)";
            }
            catch (Exception error)
            {
                return error.Message;
            }
        }

        public string SaveTemplate(string path)
        {
            if (!_matcher.HasTemplate)
                return "등록된 템플릿이 없습니다";
            try
            {
                _matcher.Save(path);
                _templatePath = path;
                return null;
            }
            catch (Exception error)
            {
                return error.Message;
            }
        }

        public string LoadTemplate(string path)
        {
            try
            {
                // 파일의 옵션까지 함께 들어온다.
                _matcher.Load(path);
                _options = _matcher.Options;
                _templatePath = path;
                RaiseStateChanged();
                return null;
            }
            catch (Exception error)
            {
                return error.Message;
            }
        }

        public GradientMatchResult[] Match(out string error)
        {
            error = null;
            if (_source == null) { error = "이미지를 먼저 열어 주세요"; return Array.Empty<GradientMatchResult>(); }
            if (!_matcher.HasTemplate) { error = "템플릿을 먼저 등록해 주세요"; return Array.Empty<GradientMatchResult>(); }
            try
            {
                return _matcher.Match(_source);
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return Array.Empty<GradientMatchResult>();
            }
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
