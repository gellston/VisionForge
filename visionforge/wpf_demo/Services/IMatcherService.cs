using System;
using System.Windows.Media.Imaging;
using VisionForge;

namespace VisionForgeDemo.Services
{
    // 검출 뷰와 설정 뷰가 같은 매처/이미지를 본다. 앱 전체에 하나만 존재하며,
    // 네이티브 핸들(VisionForge.Image, GradientMatcher)을 여기서만 소유한다.
    // ViewModel 은 이 인터페이스만 알면 된다.
    public interface IMatcherService
    {
        // 표시용 비트맵. 네이티브 이미지와 항상 같은 시점의 내용이다.
        BitmapSource SourceBitmap { get; }
        // 픽셀 크기. 오버레이 좌표는 이 크기를 그대로 쓴다.
        int SourceWidth { get; }
        int SourceHeight { get; }
        bool HasSource { get; }
        bool HasTemplate { get; }

        // 파일에서 이미지를 열어 표시용 비트맵으로 보관한다. 실패 시 false.
        bool LoadImage(string path);

        // 회전 사각형 ROI 를 소스에서 잘라 '회전 보정된'(축 정렬) 템플릿으로
        // 만든다. 무시 영역(don't care) 박스는 템플릿 좌표계(크롭 후)로 받는다.
        // ApplyTemplate 까지 미리보기 상태로 유지된다. 성공 시 null.
        string SetTemplateRotated(double left, double top, double width, double height,
                                  double angleDegrees, uint[] dontCare);
        // 방금 만든 회전 보정 템플릿 미리보기(무시 영역 박스를 그릴 기준 화면).
        BitmapSource TemplatePreview { get; }
        bool HasPendingTemplate { get; }

        // 템플릿을 등록한다(특징 추출 + 회전 캐시). 실패 시 메시지를 돌려준다.
        string ApplyTemplate();

        // 옵션은 생성 후 변경할 수 없으므로 새 매처로 교체한다.
        // 템플릿이 있었다면 템플릿 파일에서 다시 넣는다.
        string ApplyOptions(GradientMatchOptions next);
        GradientMatchOptions CurrentOptions { get; }

        string SaveTemplate(string path);
        string LoadTemplate(string path);

        // 검출. 실패 시 메시지를 돌려준다. 결과는 없으면 빈 배열이다.
        GradientMatchResult[] Match(out string error);

        // 상태가 바뀌면 뷰 모델이 갱신을 받아간다.
        event Action StateChanged;
    }
}
