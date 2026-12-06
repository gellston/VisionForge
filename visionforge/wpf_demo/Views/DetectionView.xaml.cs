using System;
using System.Windows;
using System.Windows.Input;

namespace VisionForgeDemo.Views
{
    // 이 파일의 역할은 마우스 이벤트를 ViewModel 의 좌표 메서드로 옮기는 것뿐이다.
    // 상태·명령·그리는 일은 전부 ViewModel 에 있다.
    //
    // 이벤트는 컨트롤 전체에 붙인다(드래그가 이미지 밖으로 나가도 놓치지 않게).
    // 좌표는 SourceImage 기준으로 구한다 -- Image 는 Stretch=None 이라
    // 컨트롤 좌표계와 어긋나므로 그대로 쓰면 결과가 밀린다.
    public partial class DetectionView : System.Windows.Controls.UserControl
    {
        public DetectionView()
        {
            InitializeComponent();
            // 일반 += 는 자식이 MouseLeftButtonDown 을 Handle 한 순간 도착하지 않는다
            // (투널링 Preview 는 왔으나 버블은 안 오는 증상 — 실제로 발생했다).
            // handledEventsToo=true 로 먹혔어도 받는다. 마우스 업/무브는 정상 도착 확인.
            AddHandler(MouseLeftButtonDownEvent,
                       new MouseButtonEventHandler(OnMouseDown), true);
            MouseMove += OnMouseMove;
            MouseLeftButtonUp += OnMouseUp;
        }

        private ViewModels.DetectionViewModel ViewModel =>
            DataContext as ViewModels.DetectionViewModel;

        private void OnMouseDown(object sender, MouseButtonEventArgs e)
        {
            var vm = ViewModel;
            if (vm == null)
                return;
            // Image 프레임 안인지 좌표로 판정한다 — OriginalSource 비교는 오버레이/자식
            // 구성에 취약해 이미지 밖에서도 통과하거나 이미지 안에서 거절할 수 있다.
            var probe = e.GetPosition(SourceImage);
            var inside = probe.X >= 0 && probe.Y >= 0 &&
                         probe.X <= SourceImage.ActualWidth &&
                         probe.Y <= SourceImage.ActualHeight;
            if (!inside)
                return;
            // 캡처: 포인터가 컨트롤 밖으로 나가도 MouseMove/MouseUp 을 계속 받는다.
            CaptureMouse();
            if (vm.SelectionArmed)
            {
                var p = e.GetPosition(SourceImage);
                vm.BeginSelection(p.X, p.Y);
            }
            else
            {
                // 무장하지 않은 좌클릭 드래그 = 이미지 이동(패닝).
                _panning = true;
                _panStart = e.GetPosition(Viewport);
                _panStartOffsetX = Viewport.HorizontalOffset;
                _panStartOffsetY = Viewport.VerticalOffset;
                Cursor = Cursors.SizeAll;
            }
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
            if (_panning)
            {
                var q = e.GetPosition(Viewport);
                Viewport.ScrollToHorizontalOffset(
                    _panStartOffsetX - (q.X - _panStart.X));
                Viewport.ScrollToVerticalOffset(
                    _panStartOffsetY - (q.Y - _panStart.Y));
                e.Handled = true;
                return;
            }
            // VM 이 선택 중이 아닐 때는 아무 것도 하지 않는다.
            var vm = ViewModel;
            if (vm == null) return;
            var p = e.GetPosition(SourceImage);
            vm.UpdateSelection(p.X, p.Y);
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
                return;
            }
            var vm = ViewModel;
            if (vm == null) return;
            var p = e.GetPosition(SourceImage);
            vm.EndSelection(p.X, p.Y);
            e.Handled = true;
        }
    }
}
