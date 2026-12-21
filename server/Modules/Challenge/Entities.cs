namespace Pythagore.Module.Challenge;

public class ChallengeAnswer
{
    public int Id { get; set; }
    public string UserId { get; set; } = "";
    public DateOnly Date { get; set; }
    public int QuestionId { get; set; }
    public string SelectedValue { get; set; } = "";
    public bool IsCorrect { get; set; }
    public DateTime AnsweredAt { get; set; }
}
