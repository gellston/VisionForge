using System;
using System.Windows.Media.Imaging;
using VisionForge;

namespace VisionForgeDemo.Services
{
    // 챔퍼(거리변환) 매칭 서비스. 소스/템플릿 수명 관리는 IMatcherService 와
    // 같은 표면이라 템플릿 설정 뷰도 같은 모양으로 쓴다. 차이: 옵션/결과가
    // Chamfer 계열이고, 템플릿 파일 저장/로드는 네이티브에 아직 없다.
    public interface IChamferMatcherService
    {
        BitmapSource SourceBitmap { get; }
        int SourceWidth { get; }
        int SourceHeight { get; }
        bool HasSource { get; }
        bool HasTemplate { get; }

        bool LoadImage(string path);

        // 회전 ROI 를 잘라 회전 보정 템플릿을 만든다. 무시 영역은 템플릿
        // 좌표계 박스로 받되 등록 때 배경으로 칠해 엣지에서 제외한다.
        string SetTemplateRotated(double left, double top, double width, double height,
                                  double angleDegrees, uint[] dontCare);
        BitmapSource TemplatePreview { get; }
        bool HasPendingTemplate { get; }

        string ApplyTemplate();

        // 옵션은 생성 후 변경 불가 — 새 매처로 교체하고 크롭본으로 재등록한다.
        string ApplyOptions(ChamferMatchOptions next);
        ChamferMatchOptions CurrentOptions { get; }

        ChamferMatchResult[] Match(out string error);

        event Action StateChanged;
    }
}
