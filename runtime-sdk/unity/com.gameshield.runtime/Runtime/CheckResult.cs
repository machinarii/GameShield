namespace GameShield
{
    public enum CheckStatus { Clean, TamperDetected, Diagnostic, Misconfigured, Missing, Unreadable, Unsupported }

    /// <summary>Only confirmed detections are eligible for gameplay responses.</summary>
    public readonly struct CheckResult
    {
        public CheckStatus Status { get; }
        public string Reason { get; }
        public bool CanRespond => Status == CheckStatus.TamperDetected;
        public CheckResult(CheckStatus status, string reason = null) { Status = status; Reason = reason; }
        public static CheckResult Clean => new CheckResult(CheckStatus.Clean);
    }
}
