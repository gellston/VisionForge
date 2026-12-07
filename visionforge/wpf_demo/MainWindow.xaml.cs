using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace VisionForgeDemo
{
    // 셸. 실제 화면은 Views/ 아래 두 뷰가 Region 에 들어간다.
    public partial class MainWindow : Window
    {
        // 창 프레임(타이틀바)을 다크로. Win10 2004+ 는 속성 20, 그 이전 빌드는 19 이다.
        // 둘 다 안 되면 OS 기본 프레임을 그대로 쓴다(시각 차이만 있을 뿐 기능은 같다).
        [DllImport("dwmapi.dll", PreserveSig = true)]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute,
                                                        ref int value, int size);

        public MainWindow()
        {
            InitializeComponent();
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            try
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                var dark = 1;
                if (DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int)) != 0)
                    DwmSetWindowAttribute(hwnd, 19, ref dark, sizeof(int));
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
        }
    }
}
