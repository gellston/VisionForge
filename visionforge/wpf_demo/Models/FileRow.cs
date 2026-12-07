namespace VisionForgeDemo.Models
{
    // 파일 리스트 한 줄. 리스트에는 이름을 보여주고 실제로는 경로로 연다.
    public sealed class FileRow
    {
        public FileRow(string path)
        {
            Path = path;
            Name = System.IO.Path.GetFileName(path);
        }

        public string Path { get; }
        public string Name { get; }
    }
}