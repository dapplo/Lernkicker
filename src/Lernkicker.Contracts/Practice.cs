using System.Text.Json.Serialization;

namespace Lernkicker.Contracts;

/// <summary>A quiz as the child's device receives it: no solutions (except in games, see <see cref="FallingWordsSheetDto"/>). Parts carry their original <c>Index</c>.</summary>
public sealed record SheetDto(
    string Id, string Title, string Subject, int? GradeLevel, string Language, string? Topic, int? DurationMinutes, int MaxPoints, IReadOnlyList<ExerciseSheetDto> Exercises);

public sealed record SheetItemDto(int Index, string Text, ImageDto? Image = null);

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(ClozeSheetDto), "cloze")]
[JsonDerivedType(typeof(MatchingSheetDto), "matching")]
[JsonDerivedType(typeof(OrderingSheetDto), "ordering")]
[JsonDerivedType(typeof(TrueFalseSheetDto), "trueFalse")]
[JsonDerivedType(typeof(FreeTextSheetDto), "freeText")]
[JsonDerivedType(typeof(MultipleChoiceSheetDto), "multipleChoice")]
[JsonDerivedType(typeof(WordSearchSheetDto), "wordSearch")]
[JsonDerivedType(typeof(FallingWordsSheetDto), "fallingWords")]
[JsonDerivedType(typeof(VocabularySheetDto), "vocabulary")]
[JsonDerivedType(typeof(ClockSheetDto), "clock")]
public abstract record ExerciseSheetDto(string Id, string Instruction, string? Hint, int MaxPoints)
{
    public ImageDto? Image { get; init; }
}

/// <summary>Gap i sits between Segments[i] and Segments[i + 1].</summary>
public sealed record ClozeSheetDto(string Id, string Instruction, string? Hint, int MaxPoints, IReadOnlyList<string> Segments, IReadOnlyList<string>? WordBank)
    : ExerciseSheetDto(Id, Instruction, Hint, MaxPoints);

public sealed record MatchingSheetDto(string Id, string Instruction, string? Hint, int MaxPoints, IReadOnlyList<string> Options, IReadOnlyList<SheetItemDto> Rows)
    : ExerciseSheetDto(Id, Instruction, Hint, MaxPoints);

public sealed record OrderingSheetDto(string Id, string Instruction, string? Hint, int MaxPoints, IReadOnlyList<SheetItemDto> Steps)
    : ExerciseSheetDto(Id, Instruction, Hint, MaxPoints);

public sealed record TrueFalseSheetDto(string Id, string Instruction, string? Hint, int MaxPoints, IReadOnlyList<SheetItemDto> Statements)
    : ExerciseSheetDto(Id, Instruction, Hint, MaxPoints);

public sealed record FreeTextSheetDto(string Id, string Instruction, string? Hint, int MaxPoints, IReadOnlyList<string?> FieldLabels)
    : ExerciseSheetDto(Id, Instruction, Hint, MaxPoints);

public sealed record MultipleChoiceSheetDto(string Id, string Instruction, string? Hint, int MaxPoints, IReadOnlyList<QuestionSheetDto> Questions)
    : ExerciseSheetDto(Id, Instruction, Hint, MaxPoints);

/// <summary><c>Rows</c> is the letter grid, one string per row, one letter per column.</summary>
public sealed record WordSearchSheetDto(string Id, string Instruction, string? Hint, int MaxPoints, IReadOnlyList<string> Rows, IReadOnlyList<SheetItemDto> Words)
    : ExerciseSheetDto(Id, Instruction, Hint, MaxPoints);

/// <summary>
/// A falling words game: <c>TargetCount</c> options are shown for each word, the first word falls in <c>FallSeconds</c>.
/// Each word carries its answer, because the game shows right away whether it landed on the right option.
/// </summary>
public sealed record FallingWordsSheetDto(
    string Id, string Instruction, string? Hint, int MaxPoints, IReadOnlyList<string> Options, IReadOnlyList<FallingWordDto> Words, int TargetCount, int FallSeconds)
    : ExerciseSheetDto(Id, Instruction, Hint, MaxPoints);

/// <summary>
/// A vocabulary test: per question the <c>Prompt</c> shown; <c>AsksWord</c> says whether the answer is typed in
/// <c>WordLanguage</c> (else in <c>TranslationLanguage</c>). The answer for a question goes to <c>Texts[Index]</c>.
/// </summary>
public sealed record VocabularySheetDto(
    string Id, string Instruction, string? Hint, int MaxPoints, string WordLanguage, string TranslationLanguage, IReadOnlyList<VocabularyQuestionDto> Questions)
    : ExerciseSheetDto(Id, Instruction, Hint, MaxPoints);

public sealed record VocabularyQuestionDto(int Index, string Prompt, bool AsksWord, ImageDto? Image = null);

/// <summary>
/// Reading (<c>Mode</c> "read") or setting ("set") an analog clock. Each task carries its time, so the device can
/// draw it and send it back: the set or typed time goes to <c>Texts[Index]</c>, the task's <c>Time</c> to <c>Asked[Index]</c>.
/// The long hand snaps to <c>Snap</c> minutes (5, or 1 when a time needs single minutes).
/// </summary>
public sealed record ClockSheetDto(string Id, string Instruction, string? Hint, int MaxPoints, string Mode, IReadOnlyList<ClockTaskDto> Tasks, int Snap)
    : ExerciseSheetDto(Id, Instruction, Hint, MaxPoints);

/// <summary>One clock: <c>Time</c> is "H:MM" (12-hour clock), <c>Prompt</c> how the time to set is written.</summary>
public sealed record ClockTaskDto(int Index, string Time, string Prompt);

public sealed record FallingWordDto(int Index, string Text, string Answer, ImageDto? Image = null);

/// <summary>An option's <c>Text</c> is empty when the option is a picture alone.</summary>
public sealed record QuestionSheetDto(int Index, string Text, IReadOnlyList<SheetItemDto> Options, bool MultipleAnswers, ImageDto? Image = null);

/// <summary>A child's answer to one exercise; all indices refer to the original order (see <see cref="SheetItemDto.Index"/>).</summary>
public sealed record AnswerDto
{
    /// <summary>cloze, matching, freeText: one entry per gap, row or field. vocabulary: one per question. wordSearch: per word the word if found. fallingWords: per word the option it landed on. clock: per task the time set or typed.</summary>
    public IReadOnlyList<string?>? Texts { get; init; }

    /// <summary>trueFalse: one entry per statement, null = not answered.</summary>
    public IReadOnlyList<bool?>? Truths { get; init; }

    /// <summary>ordering: step indices in the order the child tapped them.</summary>
    public IReadOnlyList<int>? Order { get; init; }

    /// <summary>multipleChoice: per question the selected option indices.</summary>
    public IReadOnlyList<IReadOnlyList<int>?>? Choices { get; init; }

    /// <summary>clock: per part the <see cref="ClockTaskDto.Time"/> the task asked for.</summary>
    public IReadOnlyList<string?>? Asked { get; init; }
}

/// <summary><c>Solution</c> is quiz content; for trueFalse it is null and <c>ExpectedTruth</c> holds the answer.</summary>
public sealed record PartResultDto(int Index, bool Correct, string? Solution, string? Explanation, bool? ExpectedTruth);

public sealed record ExerciseResultDto(string Id, string Type, string Instruction, int Points, int MaxPoints, IReadOnlyList<PartResultDto> Parts, string? Explanation, string? SolutionText);

/// <summary><c>Mark</c> is a rough German school mark (1 best, 6 worst); null for an adult.</summary>
public sealed record QuizResultDto(int Points, int MaxPoints, int Percent, int? Mark, IReadOnlyList<ExerciseResultDto> Exercises);
