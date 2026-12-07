using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace VisionForgeDemo.ViewModels
{
    // 모든 뷰 모델의 기반. 속성 변경 통지는 바인딩 갱신의 유일한 통로다.
    public abstract class ViewModelBase : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        protected void RaisePropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        // 값이 실제로 바뀌었을 때만 통보한다. 같은 값으로 통보하면 바인딩이
        // 불필요하게 갱신되므로 항상 이 경로를 쓴다.
        protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string propertyName = null)
        {
            if (EqualityComparer<T>.Default.Equals(field, value))
                return false;
            field = value;
            RaisePropertyChanged(propertyName);
            return true;
        }
    }
}
