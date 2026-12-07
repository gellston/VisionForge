using System;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace VisionForgeDemo.Views
{
    // 이 파일의 역할은 마우스 이벤트를 ViewModel 로 옮기는 것뿐이다.
    // 상태·명령·그리는 일은 전부 ViewModel 에 있다.
    // 검출 뷰의 좌클릭 드래그 = 패닝 전용 (템플릿 ROI 는 설정 탭).
    //
    // 이벤트는 컨트롤 전체에 붙인다(드래그가 이미지 밖으로 나가도 놓치지 않게).
    // 좌표는 SourceImage 기준으로 구한다 -- Image 는 Stretch=None 이라
    // 컨트롤 좌표계와 어긋나므로 그대로 쓰면 결과가 밀린다.
    public partial class ChamferDetectionView : System.Windows.Controls.UserControl
    {
        public ChamferDetectionView()
        {
            InitializeComponent();
            // 일반 += 는 자식이 MouseLeftButtonDown 을 Handle 한 순간 도착하지 않는다
            // (투널링 Preview 는 왔으나 버블은 안 오는 증상 — 실제로 발생했다).
            // handledEventsToo=true 로 먹혔어도 받는다. 마우스 업/무브는 정상 도착 확인.
            AddHandler(MouseLeftButtonDownEvent,
                       new MouseButtonEventHandler(OnMouseDown), true);
            MouseMove += OnMouseMove;
            // UP 도 handledEventsToo: 캡처 중에 자식(Button/리스트/스크롤바)이 UP 을
            // 먹으면 이벤트가 안 와 캡처가 영원히 남아 클릭이 전부 죽는다
            // (TemplateSetupView 는 처음부터 이렇게 받았다).
            AddHandler(MouseLeftButtonUpEvent,
                       new MouseButtonEventHandler(OnMouseUp), true);
        }

        private ViewModels.ChamferDetectionViewModel ViewModel =>
            DataContext as ViewModels.ChamferDetectionViewModel;

        // 눌린 곳이 버튼/텍스트박스/슬라이더/스크롤바/리스트면 개입하지 않는다.
        // 개입하면 마우스 다운에서 마우스 캡처를 뺏어 그 컨트롤의 클릭이 죽는다
        // (버튼이 Up 을 못 받아) — 실제로 드래그 추가 후 실마우스 클릭이 전부 죽었다.
        private static bool OverInteractive(DependencyObject source)
        {
            while (source != null)
            {
                if (source is ButtonBase ||
                    source is TextBoxBase ||
                    source is RangeBase ||
                    source is System.Windows.Controls.TabItem ||
                    source is System.Windows.Controls.ListBox ||
                    source is System.Windows.Controls.ListView)
                    return true;
                source = VisualTreeHelper.GetParent(source);
            }
            return false;
        }

        private void OnMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (ViewModel == null ||
                OverInteractive(e.OriginalSource as DependencyObject))
                return;
            // 패닝은 뷰포트(이미지) 안에서만 — 툴바/안내문/패널을 누르면 커서가
            // 십자로 바뀌고 뷰가 움직여 "클릭이 고장 난 것"처럼 보였다.
            var vp = e.GetPosition(Viewport);
            if (vp.X < 0 || vp.Y < 0 ||
                vp.X > Viewport.ActualWidth || vp.Y > Viewport.ActualHeight)
                return;
            // 템플릿 영역 지정은 설정 탭 전용이므로 검출 뷰의 좌클릭 드래그는
            // 항상 뷰포트 이동(패닝)이다. 캡처해서 밖으로 나가도 계속 받는다.
            CaptureMouse();
            _panning = true;
            _panStart = e.GetPosition(Viewport);
            _panStartOffsetX = Viewport.HorizontalOffset;
            _panStartOffsetY = Viewport.VerticalOffset;
            Cursor = Cursors.SizeAll;
            e.Handled = true;
        }

        // ---- 드래그 패닝 ----
        // Viewport 는 스크롤해도 좌표가 고정이라 여기 기준으로 본 포인터
        // 델타를 그대로 스크롤 오프셋에 반영하면 이미지가 커서와 붙어 움직인다.
        private bool _panning;
        private Point _panStart;
        private double _panStartOffsetX;
        private double _panStartOffsetY;

        private void OnMouseMove(object sender, MouseEventArgs e)
        {
            if (!_panning)
                return;
            var q = e.GetPosition(Viewport);
            Viewport.ScrollToHorizontalOffset(
                _panStartOffsetX - (q.X - _panStart.X));
            Viewport.ScrollToVerticalOffset(
                _panStartOffsetY - (q.Y - _panStart.Y));
            e.Handled = true;
        }

        // Ctrl+휠 = 커서 아래 이미지 좌표를 고정한 채 배율만 바꾼다.
        // LayoutTransform 이 적용된 뒤 오프셋을 다시 잡으므로 한 번 뒤로 미룬다.
        private void OnViewportWheel(object sender, MouseWheelEventArgs e)
        {
            var vm = ViewModel;
            if (vm == null || (Keyboard.Modifiers & ModifierKeys.Control) == 0 ||
                vm.SourceWidth == 0)
                return;                       // Ctrl 없으면 기본 스크롤 동작 유지
            e.Handled = true;

            var cursor = e.GetPosition(Viewport);
            var oldScale = vm.Zoom;
            var newScale = e.Delta > 0 ? oldScale * 1.25 : oldScale / 1.25;
            newScale = Math.Clamp(newScale, 0.1, 8.0);
            if (Math.Abs(newScale - oldScale) < 1e-9)
                return;

            var sourceX = (Viewport.HorizontalOffset + cursor.X) / oldScale;
            var sourceY = (Viewport.VerticalOffset + cursor.Y) / oldScale;
            vm.Zoom = newScale;
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Render,
                new Action(() =>
                {
                    Viewport.ScrollToHorizontalOffset(sourceX * newScale - cursor.X);
                    Viewport.ScrollToVerticalOffset(sourceY * newScale - cursor.Y);
                }));
        }

        // 뷰포트 실측치 — [맞춤] 배율 계산에 쓴다.
        private void OnViewportSizeChanged(object sender, SizeChangedEventArgs e)
        {
            var vm = ViewModel;
            if (vm == null) return;
            vm.ViewportWidth = e.NewSize.Width;
            vm.ViewportHeight = e.NewSize.Height;
        }

        private void OnMouseUp(object sender, MouseButtonEventArgs e)
        {
            ReleaseMouseCapture();
            if (_panning)
            {
                _panning = false;
                Cursor = Cursors.Arrow;
                e.Handled = true;
            }
        }
    }
}