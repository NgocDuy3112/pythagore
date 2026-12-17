namespace Pythagore.Judge;

/// <summary>
/// Worker chấm bài — Phase 0: skeleton. Phase 5 sẽ poll bảng submissions
/// (đối số SKIP LOCKED), compile + chạy test trong Docker sandbox (xem docs/judge.md).
/// </summary>
public class JudgeWorker(ILogger<JudgeWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Pythagore.Judge started — idle until Phase 5 wires the submission queue");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }
}
