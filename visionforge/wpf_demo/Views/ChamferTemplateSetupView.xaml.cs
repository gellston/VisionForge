using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace VisionForgeDemo.Views
{
    // 템플릿 설정 인터랙션:
    //   소스 영역  : 무장 시 드래그 = ROI(안쪽=이동, 손잡이=회전) / 무장 해제 = 패닝
    //   미리보기 영역: 드래그 = 무시 영역 박스 (무장 여부와 무관)
    // 좌표는 늘 각 Image 기준으로 구한다(GetPosition) — 줌/스크롤을 통과해도
    // 소스 픽셀 좌표가 나온다. 휠은 Ctrl 이 있을 때만 확대(뷰포트 기준).
    public partial class ChamferTemplateSetupView : UserControl
    {
        public ChamferTemplateSetupView()
        {
            InitializeComponent();
            // 버블 구독은 자식이 먹히면 안 오므로 handledEventsToo 로 받는다.
            AddHandler(MouseLeftButtonDownEvent,
                       new MouseButtonEventHandler(OnMouseDown), true);
            AddHandler(MouseMoveEvent, new MouseEventHandler(OnMouseMove), true);
            AddHandler(MouseLeftButtonUpEvent,
                       new MouseButtonEventHandler(OnMouseUp), true);

            // SizeChanged 는 DataContext 보다 먼저 올 수 있다(뷰가 만들어지는 순서).
            // 그때 뷰포트 크기를 놓치면 맞춤이 영원히 안 된다 — 설정이 붙는 순간
            // 실측치를 다시 밀어넣어 맞춤 계산을 돌린다.
            // 이벤트가 레이아웃 전/후 어디서 오든 한 번 뒤로 미뤄 ActualWidth 가
            // 확정된 뒤에 밀어넣는다 — 0 을 넣으면 맞춤 계산이 영원히 안 돈다.
            void PushViewport()
            {
                Dispatcher.BeginInvoke((Action)(() =>
                {
                    var vm = ViewModel;
                    if (vm == null) return;
                    vm.ViewportWidth = Viewport.ActualWidth;
                    vm.ViewportHeight = Viewport.ActualHeight;
                }), System.Windows.Threading.DispatcherPriority.Loaded);
            }
            DataContextChanged += (_, __) => PushViewport();
            Loaded += (_, __) => PushViewport();
        }

        private ViewModels.ChamferTemplateSetupViewModel ViewModel =>
            DataContext as ViewModels.ChamferTemplateSetupViewModel;

        private enum Mode { None, Pan, Roi, Draft, PreviewPan }
        private Mode _mode = Mode.None;
        private Point _panStart;
        private double _panStartOffsetX, _panStartOffsetY;

        // 미리보기 확대/이동은 뷰의 로컬 상태다 — VM 은 무시 영역만 다룬다.
        private bool _previewPanMode;
        private double _previewScale = 1.0;
        private Point _previewPanStart;
        private double _previewPanOffX, _previewPanOffY;

        // 버튼/텍스트박스/슬라이더/스크롤바/리스트 위의 클릭은 개입하지 않는다.
        // (개입하면 캡처를 빼앗아 클릭이 죽는다 — DetectionView 와 같은 결함.)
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
            var vm = ViewModel;
            if (vm == null ||
                OverInteractive(e.OriginalSource as DependencyObject))
                return;

            // 미리보기(무시 영역) 영역 판정 — 좌표는 PreviewImage 기준
            var pp = e.GetPosition(PreviewImage);
            var inPreview = vm.TemplatePreview != null &&
                             pp.X >= 0 && pp.Y >= 0 &&
                             pp.X <= PreviewImage.ActualWidth &&
                             pp.Y <= PreviewImage.ActualHeight;
            // 이동 툴이 켜져 있으면 프리뷰 영역 전체(이미지 밖 포함) 드래그 = 팬.
            // 끄면 기존처럼 이미지 위 드래그 = 무시 영역 박스.
            var pb = e.GetPosition(PreviewBox);
            var inBox = vm.TemplatePreview != null &&
                        pb.X >= 0 && pb.Y >= 0 &&
                        pb.X <= PreviewBox.ActualWidth && pb.Y <= PreviewBox.ActualHeight;
            if (inPreview || (_previewPanMode && inBox))
            {
                CaptureMouse();
                if (_previewPanMode)
                {
                    _mode = Mode.PreviewPan;
                    _previewPanStart = e.GetPosition(PreviewScroll);
                    _previewPanOffX = PreviewScroll.HorizontalOffset;
                    _previewPanOffY = PreviewScroll.VerticalOffset;
                    Cursor = Cursors.SizeAll;
                }
                else
                {
                    _mode = Mode.Draft;
                    vm.BeginDraftAt(pp.X, pp.Y);
                }
                e.Handled = true;
                return;
            }

            var p = e.GetPosition(SourceImage);
            var inside = p.X >= 0 && p.Y >= 0 &&
                         p.X <= SourceImage.ActualWidth &&
                         p.Y <= SourceImage.ActualHeight;

            if (vm.RoiArmed && inside)
            {
                CaptureMouse();
                if (vm.NearRotateHandle(p.X, p.Y))
                    vm.BeginRoiGesture(ViewModels.ChamferTemplateSetupViewModel.RoiGesture.Rotate, p.X, p.Y);
                else if (vm.InsideRoi(p.X, p.Y))
                    vm.BeginRoiGesture(ViewModels.ChamferTemplateSetupViewModel.RoiGesture.Move, p.X, p.Y);
                else
                    vm.BeginRoiGesture(ViewModels.ChamferTemplateSetupViewModel.RoiGesture.Draw, p.X, p.Y);
                _mode = Mode.Roi;
                e.Handled = true;
                return;
            }

            if (vm.RoiArmed && !inside)
            {
                // 무장 중 이미지 밖 클릭: 아무 것도 하지 않는다(우발적 패닝 방지)
                e.Handled = true;
                return;
            }

            // 무장 해제: 좌클릭 드래그 = 뷰포트 이동 — 뷰포트(이미지) 안에서만.
            // 툴바/안내문/라벨 클릭에 개입하면 커서가 십자로 바뀌어 고장처럼 보였다.
            var vp = e.GetPosition(Viewport);
            if (vp.X < 0 || vp.Y < 0 ||
                vp.X > Viewport.ActualWidth || vp.Y > Viewport.ActualHeight)
                return;
            CaptureMouse();
            _mode = Mode.Pan;
            _panStart = e.GetPosition(Viewport);
            _panStartOffsetX = Viewport.HorizontalOffset;
            _panStartOffsetY = Viewport.VerticalOffset;
            Cursor = Cursors.SizeAll;
            e.Handled = true;
        }

        private void OnMouseMove(object sender, MouseEventArgs e)
        {
            var vm = ViewModel;
            if (vm == null || _mode == Mode.None)
                return;
            switch (_mode)
            {
                case Mode.Pan:
                {
                    var q = e.GetPosition(Viewport);
                    Viewport.ScrollToHorizontalOffset(_panStartOffsetX - (q.X - _panStart.X));
                    Viewport.ScrollToVerticalOffset(_panStartOffsetY - (q.Y - _panStart.Y));
                    break;
                }
                case Mode.Roi:
                {
                    var p = e.GetPosition(SourceImage);
                    vm.UpdateRoiGesture(p.X, p.Y);
                    break;
                }
                case Mode.PreviewPan:
                {
                    var q = e.GetPosition(PreviewScroll);
                    PreviewScroll.ScrollToHorizontalOffset(_previewPanOffX - (q.X - _previewPanStart.X));
                    PreviewScroll.ScrollToVerticalOffset(_previewPanOffY - (q.Y - _previewPanStart.Y));
                    break;
                }
                case Mode.Draft:
                {
                    var p = e.GetPosition(PreviewImage);
                    vm.UpdateDraft(p.X, p.Y);
                    break;
                }
            }
            e.Handled = true;
        }

        private void OnMouseUp(object sender, MouseButtonEventArgs e)
        {
            ReleaseMouseCapture();
            var vm = ViewModel;
            if (vm != null)
            {
                switch (_mode)
                {
                    case Mode.Roi:
                        vm.EndRoiGesture();
                        break;
                    case Mode.Draft:
                        vm.CommitDraft();
                        break;
                }
            }
            if (_mode == Mode.Pan || _mode == Mode.PreviewPan)
                Cursor = Cursors.Arrow;
            _mode = Mode.None;
            e.Handled = true;
        }

        // Ctrl+휠 = 커서 아래 이미지 좌표를 고정한 채 배율만 바꾼다.
        private void OnViewportWheel(object sender, MouseWheelEventArgs e)
        {
            var vm = ViewModel;
            if (vm == null || (Keyboard.Modifiers & ModifierKeys.Control) == 0 ||
                vm.SourceWidth == 0)
                return;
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

        // ---- 미리보기 확대/축소/이동 ----
        // 커서 기준 확대를 위해 LayoutTransform 스케일과 ScrollViewer 오프셋을
        // 같은 식으로 다룬다(뷰포트 줌과 동일한 계산 — 커서 아래 크롭 좌표 고정).
        private void ApplyPreviewScale(double scale)
        {
            scale = Math.Clamp(scale, 0.1, 16.0);
            if (Math.Abs(scale - _previewScale) < 1e-9)
                return;
            _previewScale = scale;
            PreviewRoot.LayoutTransform = new ScaleTransform(scale, scale);
            if (PreviewZoomText != null)
                PreviewZoomText.Text = (scale * 100).ToString("0") + "%";
        }

        private void OnPreviewZoomIn(object sender, RoutedEventArgs e)
            => ApplyPreviewScale(_previewScale * 1.25);

        private void OnPreviewZoomOut(object sender, RoutedEventArgs e)
            => ApplyPreviewScale(_previewScale / 1.25);

        private void OnPreviewZoomActual(object sender, RoutedEventArgs e)
        {
            ApplyPreviewScale(1.0);
            PreviewScroll.ScrollToHorizontalOffset(0);
            PreviewScroll.ScrollToVerticalOffset(0);
        }

        private void OnPreviewZoomFit(object sender, RoutedEventArgs e)
        {
            var w = PreviewRoot.Width;
            var h = PreviewRoot.Height;
            if (w <= 0 || h <= 0 || PreviewScroll.ViewportWidth <= 0)
                return;
            ApplyPreviewScale(Math.Min(PreviewScroll.ViewportWidth / w,
                                       PreviewScroll.ViewportHeight / h));
            PreviewScroll.ScrollToHorizontalOffset(0);
            PreviewScroll.ScrollToVerticalOffset(0);
        }

        // Ctrl+휠 = 커서 아래 크롭 좌표를 고정한 채 배율만 바꾼다.
        private void OnPreviewWheel(object sender, MouseWheelEventArgs e)
        {
            if ((Keyboard.Modifiers & ModifierKeys.Control) == 0 ||
                PreviewRoot.Width <= 0 || PreviewScroll.ViewportWidth <= 0)
                return;
            e.Handled = true;

            var cursor = e.GetPosition(PreviewScroll);
            var oldScale = _previewScale;
            var newScale = Math.Clamp(e.Delta > 0 ? oldScale * 1.25 : oldScale / 1.25, 0.1, 16.0);
            if (Math.Abs(newScale - oldScale) < 1e-9)
                return;

            var contentX = (PreviewScroll.HorizontalOffset + cursor.X) / oldScale;
            var contentY = (PreviewScroll.VerticalOffset + cursor.Y) / oldScale;
            ApplyPreviewScale(newScale);
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Render,
                new Action(() =>
                {
                    PreviewScroll.ScrollToHorizontalOffset(contentX * newScale - cursor.X);
                    PreviewScroll.ScrollToVerticalOffset(contentY * newScale - cursor.Y);
                }));
        }

        private void OnPreviewPanToggled(object sender, RoutedEventArgs e)
        {
            _previewPanMode = ((System.Windows.Controls.CheckBox)sender).IsChecked == true;
            if (!_previewPanMode)
                Cursor = Cursors.Arrow;
        }

        private void OnViewportSizeChanged(object sender, SizeChangedEventArgs e)
        {
            var vm = ViewModel;
            if (vm == null)
            {
                // DataContext 가 아직 안 붙었으면 레이아웃이 끝난 뒤 다시 밀어넣는다.
                Dispatcher.BeginInvoke((Action)(() =>
                {
                    var late = ViewModel;
                    if (late == null) return;
                    late.ViewportWidth = Viewport.ActualWidth;
                    late.ViewportHeight = Viewport.ActualHeight;
                }), System.Windows.Threading.DispatcherPriority.Loaded);
                return;
            }
            vm.ViewportWidth = e.NewSize.Width;
            vm.ViewportHeight = e.NewSize.Height;
        }
    }
}