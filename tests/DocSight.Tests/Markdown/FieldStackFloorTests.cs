using System.Reflection;
using System.Text;
using DocSight.Internal.Conversion;
using Xunit;

namespace DocSight.Tests.Markdown;

public sealed class FieldStackFloorTests
{
    private static void Instruction(FieldStack fields, string text) => fields.AppendInstruction(Encoding.ASCII.GetBytes(text));

    private static string Top(FieldStack fields) => Encoding.ASCII.GetString(fields.TopInstruction);

    private static int Value(FieldStack fields, string name) =>
        (int)typeof(FieldStack).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(fields)!;

    [Fact]
    public void PushStory_StartsEmptyAndKeepsTheOuterFields()
    {
        using var fields = new FieldStack();
        fields.Begin(1);
        Instruction(fields, "HYPERLINK \"a\"");

        FieldStack.Mark mark = fields.PushStory();

        Assert.Equal(1, fields.Count);
        Assert.False(fields.InInstruction);
        Assert.Equal(string.Empty, Top(fields));
        Assert.False(fields.TopInstructionIsCut);
        fields.PopStory(mark);
        Assert.True(fields.InInstruction);
        Assert.Equal("HYPERLINK \"a\"", Top(fields));
    }

    [Fact]
    public void Story_InsideAnInstruction_DoesNotOverwriteTheOuterInstructionBytes()
    {
        using var fields = new FieldStack();
        fields.Begin(1);
        Instruction(fields, "HYPERLINK \"https://example.com/outer\"");

        FieldStack.Mark mark = fields.PushStory();
        fields.Begin(2);
        Instruction(fields, new string('x', 200));
        Assert.Equal(new string('x', 200), Top(fields));
        fields.PopStory(mark);

        Assert.Equal("HYPERLINK \"https://example.com/outer\"", Top(fields));

        // The outer instruction goes on where it stopped.
        Instruction(fields, " \\l");
        Assert.Equal("HYPERLINK \"https://example.com/outer\" \\l", Top(fields));
    }

    [Fact]
    public void Story_ThatFillsTheArena_CutsItsOwnInstructionAndLeavesTheOuterOne()
    {
        using var fields = new FieldStack();
        fields.Begin(1);
        Instruction(fields, "OUTER");
        FieldStack.Mark mark = fields.PushStory();
        fields.Begin(2);

        Instruction(fields, new string('y', FieldStack.InstructionBytes));

        Assert.True(fields.TopInstructionIsCut);
        Assert.Equal(FieldStack.InstructionBytes - "OUTER".Length, fields.TopInstruction.Length);
        fields.PopStory(mark);
        Assert.False(fields.TopInstructionIsCut);
        Assert.Equal("OUTER", Top(fields));
    }

    [Fact]
    public void Abandon_AtTheFloor_ChargesTheStoryAndNeverTheOuterField()
    {
        using var fields = new FieldStack();
        fields.Begin(1);
        Instruction(fields, "OUTER");
        FieldStack.Mark mark = fields.PushStory();
        fields.Begin(5);

        fields.Abandon(5);

        Assert.Equal(1, fields.Count);
        Assert.Equal(1, Value(fields, "_rootAbandoned"));

        // The end that belongs to the abandoned field is counted down, and the outer field stays open.
        fields.End();
        Assert.Equal(1, fields.Count);
        Assert.Equal(0, Value(fields, "_rootAbandoned"));
        fields.PopStory(mark);

        Assert.Equal(1, fields.Count);
        Assert.True(fields.InInstruction);

        // The outer field has no abandoned field below it, so its own end closes it.
        fields.End();
        Assert.Equal(0, fields.Count);
        Assert.False(fields.InInstruction);
    }

    [Fact]
    public void Abandon_InAStory_DoesNotAbandonAnOuterFieldOfTheSameParagraph()
    {
        using var fields = new FieldStack();
        fields.Begin(3);
        FieldStack.Mark mark = fields.PushStory();

        fields.Abandon(3);

        Assert.Equal(1, fields.Count);
        fields.PopStory(mark);
        Assert.Equal(1, fields.Count);
        Assert.True(fields.InInstruction);
    }

    [Fact]
    public void ClearLinkMarks_InAStory_LeavesTheMarksOfOuterFields()
    {
        using var fields = new FieldStack();
        fields.Begin(1);
        Instruction(fields, "HYPERLINK \"a\"");
        Assert.Equal(FieldKind.Hyperlink, fields.Separate());
        fields.MarkLinkOpened();

        FieldStack.Mark mark = fields.PushStory();
        fields.Begin(2);
        Instruction(fields, "HYPERLINK \"b\"");
        fields.Separate();
        fields.MarkLinkOpened();
        fields.ClearLinkMarks();
        Assert.Equal(0, fields.End().Links);
        fields.PopStory(mark);

        Assert.Equal(1, fields.End().Links);
    }

    [Fact]
    public void End_WithNoFieldAboveTheFloor_IsIgnored()
    {
        using var fields = new FieldStack();
        fields.Begin(1);
        Instruction(fields, "OUTER");
        FieldStack.Mark mark = fields.PushStory();

        FieldStack.FieldEnd ended = fields.End();

        Assert.Equal(default, ended);
        Assert.Equal(1, fields.Count);
        Assert.Null(fields.Separate());
        fields.AppendInstruction("ignored"u8);
        fields.PopStory(mark);
        Assert.Equal("OUTER", Top(fields));
    }

    [Fact]
    public void PopTo_NeverClosesAFieldBelowTheFloor()
    {
        using var fields = new FieldStack();
        fields.Begin(1);
        FieldStack.Mark mark = fields.PushStory();
        fields.Begin(2);

        fields.PopTo(0);

        Assert.Equal(1, fields.Count);
        fields.PopStory(mark);
    }

    [Fact]
    public void Begin_InTwoStories_SharesTheCapOfSixtyFourFields()
    {
        using var fields = new FieldStack();
        for (int i = 0; i < 40; i++)
        {
            fields.Begin(1);
        }

        FieldStack.Mark mark = fields.PushStory();
        for (int i = 0; i < FieldStack.MaxFields - 40; i++)
        {
            fields.Begin(2);
        }

        var error = Assert.Throws<DocSightException>(() => fields.Begin(2));
        Assert.Equal(DocSightErrorKind.LimitExceeded, error.Kind);
        fields.PopStory(mark);
        Assert.Equal(40, fields.Count);
    }

    [Fact]
    public void PopStory_RestoresTheFourValuesOfTheOuterStory()
    {
        using var fields = new FieldStack();

        // An outer story with a removed field below its first field, one field in the instruction state and bytes in the arena.
        fields.Begin(1);
        fields.Abandon(1);
        fields.Begin(2);
        Instruction(fields, "OUTER");
        FieldStack.Mark outer = fields.PushStory();
        fields.Begin(3);
        Instruction(fields, "INNER");
        FieldStack.Mark inner = fields.PushStory();
        fields.Begin(4);
        fields.Abandon(4);

        int floor = Value(fields, "_floor");
        int instructionFrames = Value(fields, "_instructionFrames");
        int rootAbandoned = Value(fields, "_rootAbandoned");
        int arenaFloor = Value(fields, "_arenaFloor");
        Assert.Equal(2, floor);
        Assert.Equal(0, instructionFrames);
        Assert.Equal(1, rootAbandoned);
        Assert.Equal("OUTER".Length + "INNER".Length, arenaFloor);

        fields.PopStory(inner);

        Assert.Equal(1, Value(fields, "_floor"));
        Assert.Equal(1, Value(fields, "_instructionFrames"));
        Assert.Equal(0, Value(fields, "_rootAbandoned"));
        Assert.Equal("OUTER".Length, Value(fields, "_arenaFloor"));
        Assert.Equal("INNER", Top(fields));

        fields.PopStory(outer);

        Assert.Equal(0, Value(fields, "_floor"));
        Assert.Equal(1, Value(fields, "_instructionFrames"));
        Assert.Equal(1, Value(fields, "_rootAbandoned"));
        Assert.Equal(0, Value(fields, "_arenaFloor"));
        Assert.Equal(1, fields.Count);
        Assert.Equal("OUTER", Top(fields));
    }

    [Fact]
    public void Reset_ClearsTheFloor()
    {
        using var fields = new FieldStack();
        fields.Begin(1);
        fields.PushStory();

        fields.Reset();

        Assert.Equal(0, Value(fields, "_floor"));
        Assert.Equal(0, Value(fields, "_arenaFloor"));
        fields.Begin(2);
        Assert.Equal(1, fields.Count);
        Assert.True(fields.InInstruction);
    }
}
