namespace SurveyLive.Models;

public record SurveyRow(int Id, string Title, int Questions, int Sessions);
public record SurveyDetails(Survey Survey, List<SurveySession> Sessions);
public record Participation(SurveySession Session, Survey Survey, Dictionary<int, int> Choices);
public record SessionResults(SurveySession Session, Survey Survey, Dictionary<int, int> Counts);

public class SurveyInput
{
    public string? Title { get; set; }
    public List<QuestionInput> Questions { get; set; } = [new()];
}

public class QuestionInput
{
    public string? Text { get; set; }
    public string? Options { get; set; }
    public string[] GetOptions() => (Options ?? "").Split('\n',
        StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
