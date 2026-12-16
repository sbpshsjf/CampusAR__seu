namespace SRTP.Tour.Exhibits
{
    /// <summary>展台上的一个操作按钮：id 写进研究日志，label 是按钮文字；enabled 决定能不能点，primary 用金色主按钮样式。</summary>
    public sealed class ExhibitAction
    {
        public string id;
        public string label;
        public bool enabled;
        public bool primary;

        public ExhibitAction(string id, string label)
        {
            this.id = id;
            this.label = label;
        }
    }
}
