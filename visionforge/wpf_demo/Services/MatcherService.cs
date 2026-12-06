using System;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VisionForge;

namespace VisionForgeDemo.Services
{
    public sealed class MatcherService : IMatcherService, IDisposable
    {
        private VisionForge.Image _source;
        private BitmapSource _sourceBitmap;
        private VisionForge.Image _pendingTemplate;   // 드래그로 지정만 된 상태
        private VisionForge.Image _template;          // 등록에 성공한 템플릿
        private ShapeMatcher _matcher;
        private ShapeMatchOptions _options;
        private string _templatePath;                 // 마지막 저장/로드 경로

        public MatcherService()
        {
            // 네이티브 기본값은 다중 검출에서 재현율이 낮다(15개 중 1~3개).
            // 핀 15/15 검출로 검증한 권장 구성을 기본값으로 심는다
            // (result_render 권장 인자와 동일: 검증 구성의 minScore 0.55, th 12,
            //  level 4, step 2, dr 0, rad 1, edge 0, cand 64, aStep 2, aScan 4).
            _options = new ShapeMatchOptions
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
                NmsAngleDegrees = 30.0,
                RefinePositionRadius = 1,
            };
            _matcher = new ShapeMatcher(_options);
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
        public ShapeMatchOptions CurrentOptions => _options;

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

        public void SetTemplateRegion(int x, int y, int width, int height)
        {
            if (_source == null)
                throw new InvalidOperationException("이미지가 없습니다");
            _pendingTemplate?.Dispose();
            _pendingTemplate = _source.Crop((uint)x, (uint)y, (uint)width, (uint)height);
            RaiseStateChanged();
        }

        public string ApplyTemplate()
        {
            if (_pendingTemplate == null)
                return "템플릿 영역이 지정되지 않았습니다";
            try
            {
                _matcher.SetTemplate(_pendingTemplate);
                // _pendingTemplate 를 그대로 둔다: 옵션 교체 후 재등록에 쓴다.
                _template = _pendingTemplate;
                RaiseStateChanged();
                return null;
            }
            catch (Exception error)
            {
                return error.Message;
            }
        }

        public string ApplyOptions(ShapeMatchOptions next)
        {
            try
            {
                // 검증은 네이티브 validate_options 가 한다. 실패하면 매처를 바꾸지 않는다.
                var fresh = new ShapeMatcher(next);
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
                    try { _matcher.SetTemplate(_template); restored = _matcher.HasTemplate; }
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

        public ShapeMatchResult[] Match(out string error)
        {
            error = null;
            if (_source == null) { error = "이미지를 먼저 열어 주세요"; return Array.Empty<ShapeMatchResult>(); }
            if (!_matcher.HasTemplate) { error = "템플릿을 먼저 등록해 주세요"; return Array.Empty<ShapeMatchResult>(); }
            try
            {
                return _matcher.Match(_source);
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return Array.Empty<ShapeMatchResult>();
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
