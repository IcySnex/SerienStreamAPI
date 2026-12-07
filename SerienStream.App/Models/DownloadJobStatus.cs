namespace SerienStream.App.Models;

public enum DownloadJobStatus
{
    Queued,
    Running,
    Completed,
    Failed,
    Cancelled
}
