namespace Pseudo3D.Tracking
{
    /// <summary>デバッグ画面に出すトラッカー固有の情報（任意で実装）。</summary>
    public interface ITrackerDiagnostics
    {
        string DisplayName { get; }
        string DiagnosticsText { get; }
    }
}
