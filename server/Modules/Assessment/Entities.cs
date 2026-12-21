namespace Pythagore.Module.Assessment;

public enum ShowResultPolicy
{
    Immediate,
    AfterClose,
    Never
}

public enum AttemptStatus
{
    InProgress,
    Submitted
}

public enum AttemptKind
{
    Room,
    Mock
}

public class ExamRoom
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string Title { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string CreatedBy { get; set; } = "";
    public DateTime OpensAt { get; set; }
    public DateTime ClosesAt { get; set; }
    public int DurationMinutes { get; set; }
    public bool ShuffleQuestions { get; set; }
    public bool ShuffleOptions { get; set; }
    public ShowResultPolicy ShowResultPolicy { get; set; }
    public DateTime CreatedAt { get; set; }
    public ICollection<ExamQuestion> Questions { get; set; } = [];
    public ICollection<ExamAttempt> Attempts { get; set; } = [];
}

public class ExamQuestion
{
    public int Id { get; set; }
    public int RoomId { get; set; }
    public ExamRoom? Room { get; set; }
    public int Order { get; set; }
    public int? QuestionId { get; set; }
    public string Snapshot { get; set; } = "";
}

public class ExamAttempt
{
    public int Id { get; set; }
    public AttemptKind Kind { get; set; }
    public int? RoomId { get; set; }
    public ExamRoom? Room { get; set; }
    public string? QuestionSet { get; set; }
    public string UserId { get; set; } = "";
    public string StudentName { get; set; } = "";
    public DateTime StartedAt { get; set; }
    public DateTime DeadlineAt { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public bool AutoSubmitted { get; set; }
    public AttemptStatus Status { get; set; }
    public decimal? Score { get; set; }
    public ICollection<AttemptAnswer> Answers { get; set; } = [];
}

public class AttemptAnswer
{
    public int Id { get; set; }
    public int AttemptId { get; set; }
    public ExamAttempt? Attempt { get; set; }
    public int? ExamQuestionId { get; set; }
    public int? QuestionIndex { get; set; }
    public string Value { get; set; } = "";
    public bool? IsCorrect { get; set; }
    public decimal PointsEarned { get; set; }
    public DateTime UpdatedAt { get; set; }
}
