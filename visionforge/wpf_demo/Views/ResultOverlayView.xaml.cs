using System.Windows.Controls;

namespace VisionForgeDemo.Views
{
    // 검출 결과 전용 뷰 — DetectionView 에서 분리했다.
    // ItemsControl 를 상속하므로 바깥에서는 ItemsSource 바인딩만 쓰면 된다.
    public partial class ResultOverlayView : ItemsControl
    {
        public ResultOverlayView()
        {
            InitializeComponent();
        }
    }
}