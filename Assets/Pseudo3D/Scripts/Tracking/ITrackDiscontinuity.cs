namespace Pseudo3D.Tracking
{
    /// <summary>
    /// 追跡を続けたまま出力が不連続に跳んだこと（フィルタの作り直しなど）を知らせる。
    /// 受け取る側（FallbackController）は、値が変わったら補間して移る。
    /// </summary>
    public interface ITrackDiscontinuity
    {
        /// <summary>不連続が起きるたびに増える通し番号。</summary>
        int DiscontinuityCount { get; }
    }
}
