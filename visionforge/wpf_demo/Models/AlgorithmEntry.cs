using Prism.Mvvm;

namespace VisionForgeDemo.Models
{
    // 좌측 메뉴의 감지 알고리즘 항목. Key 는 셸이 선택된 알고리즘의 전체 뷰를
    // 가리는 기준이 된다 (지금은 shape_matching 한 종류).
    public sealed class AlgorithmEntry : BindableBase
    {
        private bool _isSelected;

        public AlgorithmEntry(string key, string name)
        {
            Key = key;
            Name = name;
        }

        public string Key { get; }
        public string Name { get; }

        public bool IsSelected
        {
            get => _isSelected;
            set => SetProperty(ref _isSelected, value);
        }
    }
}
