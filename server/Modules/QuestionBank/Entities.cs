namespace Pythagore.Module.QuestionBank;

public enum QuestionType
{
    SingleChoice,
    TrueFalse,
    NumberInput
}

public enum QuestionDifficulty
{
    Easy,
    Medium,
    Hard
}

public enum QuestionVisibility
{
    Private,
    Public
}

public enum QuestionDomain
{
    KhaoSatHamSo,
    HamSoMuiLog,
    NguyenHamTichPhan,
    SoPhuc,
    LuongGiac,
    ToHopXacSuat,
    CapSo,
    DaySo,
    KhoiDaDien,
    KhoiTronXoay,
    HinhHocKhongGian,
    HinhOxyz
}

public class QuestionFolder
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string OwnerId { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}

public class Question
{
    public int Id { get; set; }
    public QuestionType Type { get; set; }
    public QuestionDomain Domain { get; set; }
    public string Statement { get; set; } = "";
    public string? Solution { get; set; }
    public string? CorrectValue { get; set; }
    public QuestionDifficulty Difficulty { get; set; }
    public QuestionVisibility Visibility { get; set; }
    public int? FolderId { get; set; }
    public QuestionFolder? Folder { get; set; }
    public string CreatedBy { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public ICollection<QuestionOption> Options { get; set; } = [];
}

public class QuestionOption
{
    public int Id { get; set; }
    public int QuestionId { get; set; }
    public Question? Question { get; set; }
    public int Order { get; set; }
    public string Text { get; set; } = "";
    public bool CorrectFlag { get; set; }
}
