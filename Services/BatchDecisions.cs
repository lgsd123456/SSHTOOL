namespace KiroSSH.Services
{
    public enum ConflictAction { Replace, Skip, Rename, Cancel }
    public enum ErrorAction { Retry, Skip, Abort }

    // Remembers "apply to all" choices for one transfer batch.
    public class BatchDecisions
    {
        public ConflictAction? RememberedConflict { get; private set; }
        public ErrorAction? RememberedError { get; private set; }

        // "Retry + apply to all": each later error gets one silent retry, then the user is asked.
        public bool AutoRetryOnce { get; private set; }

        public void RecordConflict(ConflictAction action, bool applyToAll)
        {
            if (applyToAll && action != ConflictAction.Cancel) RememberedConflict = action;
        }

        public void RecordError(ErrorAction action, bool applyToAll)
        {
            if (!applyToAll) return;
            if (action == ErrorAction.Retry) AutoRetryOnce = true;
            else RememberedError = action;
        }

        // Decision to apply without asking, or null when the user must be asked.
        // attempt = number of failed tries so far for the current item (0 = first failure).
        public ErrorAction? AutoDecideError(int attempt)
        {
            if (RememberedError.HasValue) return RememberedError.Value;
            if (AutoRetryOnce && attempt == 0) return ErrorAction.Retry;
            return null;
        }
    }
}
