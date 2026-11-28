using Lernkicker.Domain.Quizzes;

namespace Lernkicker.Domain.Tests;

public class ClockTests
{
    private static ClockExercise Random(int count = 5, int step = 5, ClockMode mode = ClockMode.Set) =>
        new() { Id = "clock", Instruction = "Stelle die Uhr.", Count = count, MinuteStep = step, Mode = mode };

    [Theory]
    [InlineData("3:45", 3, 45)]
    [InlineData("03:45", 3, 45)]
    [InlineData(" 3.45 ", 3, 45)]
    [InlineData("15:45", 3, 45)]
    [InlineData("12:05", 12, 5)]
    [InlineData("0:30", 12, 30)]
    [InlineData("7:05 Uhr", 7, 5)]
    public void Typed_times_are_read(string text, int hour, int minute) =>
        Assert.Equal(new ClockTime(hour, minute), ClockTime.Parse(text));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("halb vier")]
    [InlineData("3:75")]
    [InlineData("25:00")]
    [InlineData("345")]
    public void Other_text_is_no_time(string? text) => Assert.Null(ClockTime.Parse(text));

    [Theory]
    [InlineData(3, 0, "drei Uhr")]
    [InlineData(1, 0, "ein Uhr")]
    [InlineData(3, 15, "Viertel nach drei")]
    [InlineData(3, 30, "halb vier")]
    [InlineData(12, 30, "halb eins")]
    [InlineData(3, 45, "Viertel vor vier")]
    [InlineData(3, 25, "fünf vor halb vier")]
    [InlineData(3, 35, "fünf nach halb vier")]
    [InlineData(11, 50, "zehn vor zwölf")]
    public void German_words(int hour, int minute, string words) =>
        Assert.Equal(words, new ClockTime(hour, minute).Words("de"));

    [Theory]
    [InlineData(3, 30, "half past three")]
    [InlineData(3, 45, "quarter to four")]
    [InlineData(3, 25, "twenty-five past three")]
    [InlineData(12, 0, "twelve o'clock")]
    public void English_words(int hour, int minute, string words) =>
        Assert.Equal(words, new ClockTime(hour, minute).Words("en-GB"));

    [Fact]
    public void Single_minutes_and_other_languages_have_no_words()
    {
        Assert.Null(new ClockTime(3, 37).Words("de"));
        Assert.Null(new ClockTime(3, 30).Words("nl"));
    }

    [Fact]
    public void The_Bavarian_quarters() =>
        Assert.Equal(("viertel vier", "dreiviertel vier"), (new ClockTime(3, 15).Bavarian(), new ClockTime(3, 45).Bavarian()));

    [Fact]
    public void Random_times_follow_the_step_and_differ()
    {
        var times = Random(count: 8, step: 15).Round(new Random(3));

        Assert.Equal(8, times.Count);
        Assert.All(times, t => Assert.Equal(0, t.Minute % 15));
        Assert.All(times, t => Assert.InRange(t.Hour, 1, 12));
        Assert.Equal(8, times.Distinct().Count());
    }

    [Fact]
    public void Every_round_draws_new_times()
    {
        var exercise = Random();
        var rounds = Enumerable.Range(0, 5).Select(seed => string.Join(",", exercise.Round(new Random(seed)))).ToList();

        Assert.True(rounds.Distinct().Count() > 1);
    }

    [Fact]
    public void Full_hours_only_have_twelve_times_but_more_can_be_asked() =>
        Assert.Equal(20, Random(count: 20, step: 60).Round(new Random(1)).Count);

    [Fact]
    public void The_sheet_carries_the_times_and_prompts()
    {
        var sheet = Assert.IsType<ClockSheet>(ExerciseSheet.For(Random(count: 3, step: 30), true, new Random(2), "de"));

        Assert.Equal(3, sheet.Tasks.Count);
        Assert.Equal(5, sheet.Snap);
        Assert.All(sheet.Tasks, t => Assert.Equal($"{ClockTime.Parse(t.Time)!.Value.Words("de")} ({t.Time})", t.Prompt));
    }

    [Fact]
    public void A_digital_prompt_has_no_words()
    {
        var exercise = new ClockExercise { Id = "c", Instruction = "x", Times = ["3:45"], Prompt = ClockPrompt.Digital };

        var sheet = Assert.IsType<ClockSheet>(ExerciseSheet.For(exercise, false, new Random(1), "de"));

        Assert.Equal("3:45", sheet.Tasks.Single().Prompt);
    }

    [Fact]
    public void A_drawn_time_counts_when_the_clock_shows_it()
    {
        var answer = new ExerciseAnswer { Asked = ["3:45", "7:30", "11:05", "12:00", "6:15"], Texts = ["3:45", "19:30", "11:50", null, "6:15"] };

        var result = Grader.GradeExercise(Random(), answer);

        Assert.Equal([true, true, false, false, true], result.Parts.Select(p => p.Correct));
        Assert.Equal("11:05", result.Parts[2].Solution);
        Assert.Equal(3, result.Points);
    }

    [Fact]
    public void A_time_the_exercise_could_not_draw_does_not_count()
    {
        // Steps of 15 minutes: 3:07 cannot have been asked
        var result = Grader.GradeExercise(Random(count: 1, step: 15), new ExerciseAnswer { Asked = ["3:07"], Texts = ["3:07"] });

        Assert.False(result.Parts.Single().Correct);
    }

    [Fact]
    public void Fixed_times_are_graded_against_the_file_not_the_device()
    {
        var exercise = new ClockExercise { Id = "c", Instruction = "x", Times = ["3:45", "7:30"], Mode = ClockMode.Read };

        var result = Grader.GradeExercise(exercise, new ExerciseAnswer { Asked = ["1:00", "1:00"], Texts = ["1:00", "7:30"] });

        Assert.Equal([false, true], result.Parts.Select(p => p.Correct));
    }

    [Fact]
    public void Times_in_the_file_must_be_times()
    {
        var quiz = new Quiz
        {
            Format = Quiz.FormatV1, Id = "clock-quiz", Title = "Uhr", Subject = "math",
            Exercises = [new ClockExercise { Id = "c", Instruction = "x", Times = ["3:45", "13:99"] }],
        };

        var issue = Assert.Single(QuizRules.Check(quiz));
        Assert.Equal(QuizIssueCodes.InvalidTime, issue.Code);
        Assert.Equal("exercises/0/times/1", issue.Path);
    }
}
