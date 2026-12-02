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
            MouseLeftButtonDown += OnMouseDown;
            MouseMove += OnMouseMove;
            MouseLeftButtonUp += OnMouseUp;
        }

        private ViewModels.DetectionViewModel ViewModel =>
            DataContext as ViewModels.DetectionViewModel;

        private void OnMouseDown(object sender, MouseButtonEventArgs e)
        {
            var vm = ViewModel;
            if (vm == null || !ReferenceEquals(e.OriginalSource, SourceImage) &&
                !SourceImage.IsMouseOver)
                return;
            var p = e.GetPosition(SourceImage);
            vm.BeginSelection(p.X, p.Y);
            e.Handled = true;
        }

        private void OnMouseMove(object sender, MouseEventArgs e)
        {
            // VM 이 선택 중이 아닐 때는 아무 것도 하지 않는다.
            var vm = ViewModel;
            if (vm == null) return;
            var p = e.GetPosition(SourceImage);
            vm.UpdateSelection(p.X, p.Y);
        }

        private void OnMouseUp(object sender, MouseButtonEventArgs e)
        {
            var vm = ViewModel;
            if (vm == null) return;
            var p = e.GetPosition(SourceImage);
            vm.EndSelection(p.X, p.Y);
            e.Handled = true;
        }
    }
}
