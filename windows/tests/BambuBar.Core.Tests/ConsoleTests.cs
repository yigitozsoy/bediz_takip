using BambuBar.Core.App;

namespace BambuBar.Core.Tests;

/// <summary>bediz's developer console: the key under Esc, the command line and the pipe to the running copy.</summary>
public class ConsoleTests
{
    private static ConsoleKeyAction Press(bool shift = false, bool ctrlOrAlt = false, bool devMode = true, bool open = false,
        bool inLine = false, bool lineEmpty = true, bool inText = false, bool dialog = false, int scan = ConsoleKeys.ScanCode,
        int vk = ConsoleKeys.VirtualKey) =>
        ConsoleKeys.Decide(scan, vk, shift, ctrlOrAlt, devMode, open, inLine, lineEmpty, inText, dialog);

    [Fact]
    public void ShiftTogglesDeveloperMode()
    {
        Assert.Equal(ConsoleKeyAction.ToggleDevMode, Press(shift: true, devMode: false));
        Assert.Equal(ConsoleKeyAction.ToggleDevMode, Press(shift: true, devMode: true));
        // In a text field Shift+the key types its character (é on Turkish-Q).
        Assert.Equal(ConsoleKeyAction.None, Press(shift: true, inText: true));
    }

    [Fact]
    public void KeyOpensOnlyInDeveloperMode()
    {
        Assert.Equal(ConsoleKeyAction.None, Press(devMode: false));
        Assert.Equal(ConsoleKeyAction.ToggleConsole, Press());
        Assert.Equal(ConsoleKeyAction.ToggleConsole, Press(open: true));
    }

    [Fact]
    public void TextFieldsTypeTheKey()
    {
        Assert.Equal(ConsoleKeyAction.None, Press(inText: true));
        // The console's own line: types while there's text, closes when empty.
        Assert.Equal(ConsoleKeyAction.None, Press(open: true, inLine: true, inText: true, lineEmpty: false));
        Assert.Equal(ConsoleKeyAction.CloseConsole, Press(open: true, inLine: true, inText: true, lineEmpty: true));
    }

    [Fact]
    public void DialogsModifiersAndOtherKeysAreLeftAlone()
    {
        Assert.Equal(ConsoleKeyAction.None, Press(dialog: true));
        Assert.Equal(ConsoleKeyAction.None, Press(dialog: true, shift: true));
        Assert.Equal(ConsoleKeyAction.None, Press(ctrlOrAlt: true));
        Assert.Equal(ConsoleKeyAction.None, Press(scan: 30, vk: 0x41));
    }

    [Fact]
    public void EscapeClosesAnOpenConsole()
    {
        Assert.Equal(ConsoleKeyAction.CloseConsole, Press(scan: 1, vk: ConsoleKeys.Escape, open: true));
        Assert.Equal(ConsoleKeyAction.None, Press(scan: 1, vk: ConsoleKeys.Escape, open: false));
    }

    [Fact]
    public void ScanCodeComesFromTheMessage()
    {
        // WM_KEYDOWN lParam of the key under Esc: repeat 1, scan code 0x29.
        const long down = 0x00290001;
        Assert.Equal(41, ConsoleKeys.ScanCodeOf(down));
        Assert.False(ConsoleKeys.IsRepeat(down));
        Assert.True(ConsoleKeys.IsRepeat(down | (1L << 30)));
        Assert.True(ConsoleKeys.IsConsoleKey(41, 0xDE));
        Assert.True(ConsoleKeys.IsConsoleKey(0, ConsoleKeys.VirtualKey));
        Assert.False(ConsoleKeys.IsConsoleKey(40, ConsoleKeys.VirtualKey));
    }

    [Fact]
    public void SplitKeepsQuotedWords()
    {
        Assert.Equal(["status", "X1 Carbon"], ConsoleCommands.Split("status \"X1 Carbon\""));
        Assert.Equal(["pref", "a b", "c"], ConsoleCommands.Split("  pref 'a b'   c "));
        Assert.Equal(["say", "he said \"hi\""], ConsoleCommands.Split("say \"he said \\\"hi\\\"\""));
        Assert.Equal(["open", @"C:\temp\a.txt"], ConsoleCommands.Split(@"open C:\temp\a.txt"));
        Assert.Equal(["x", ""], ConsoleCommands.Split("x \"\""));
        Assert.Empty(ConsoleCommands.Split("   "));
        Assert.Throws<ConsoleError>(() => ConsoleCommands.Split("status \"X1"));
    }

    private static ConsoleCommands Sample()
    {
        var c = new ConsoleCommands();
        c.Add("echo", "echo <text>", () => "echo", args => string.Join(' ', args));
        c.Add("fail", "fail", () => "fail", _ => throw new ConsoleError("nope"));
        c.Add("crash", "crash", () => "crash", _ => throw new InvalidOperationException("boom"));
        c.Add("theme", "theme <name>", () => "theme", _ => "", () => ["amoled", "white", "light_gray", "graphite"]);
        return c;
    }

    [Fact]
    public void RunGivesCodes()
    {
        var c = Sample();
        Assert.Equal(new ConsoleResult(0, "a b"), c.RunLine("echo a   b"));
        Assert.Equal(new ConsoleResult(0, "a b"), c.RunLine("ECHO 'a b'"));
        Assert.Equal(new ConsoleResult(1, "nope"), c.RunLine("fail"));
        Assert.Equal(1, c.RunLine("crash").Code);
        Assert.Contains("boom", c.RunLine("crash").Text);
        Assert.Equal(2, c.RunLine("nosuch").Code);
        Assert.Equal(1, c.RunLine("echo \"open").Code);
        Assert.Equal(new ConsoleResult(0, ""), c.RunLine(""));
        Assert.Equal(2, c.Run([]).Code);
    }

    [Fact]
    public void HelpListsEveryCommand()
    {
        var help = Sample().RunLine("help");
        Assert.Equal(0, help.Code);
        foreach (var name in new[] { "echo <text>", "fail", "theme <name>", "help", "clear", "exit" }) Assert.Contains(name, help.Text);
    }

    [Fact]
    public void TabCompletes()
    {
        var c = Sample();
        Assert.Equal(["theme"], c.Complete("th"));
        Assert.Equal(["echo", "exit"], c.Complete("e"));
        Assert.Equal(["theme amoled"], c.Complete("theme am"));
        Assert.Equal(["theme light_gray"], c.Complete("theme L"));
        Assert.Equal(4, c.Complete("theme ").Count);
        Assert.Empty(c.Complete("echo x"));
        Assert.Empty(c.Complete("nosuch "));
        Assert.Equal("e", ConsoleCommands.CommonPrefix(c.Complete("e")));
        Assert.Equal("theme ", ConsoleCommands.CommonPrefix(c.Complete("theme ")));
    }

    [Fact]
    public void HistoryWalksBackAndForth()
    {
        var h = new ConsoleHistory(["a", "", "b"]);
        Assert.Equal(["a", "b"], h.Lines);
        h.Add("c");
        h.Add("c");
        Assert.Equal(["a", "b", "c"], h.Lines);
        Assert.Equal("c", h.Previous());
        Assert.Equal("b", h.Previous());
        Assert.Equal("a", h.Previous());
        Assert.Equal("a", h.Previous());
        Assert.Equal("b", h.Next());
        Assert.Equal("c", h.Next());
        Assert.Equal("", h.Next());
        Assert.Equal("", h.Next());
        Assert.Null(new ConsoleHistory().Previous());
    }

    [Fact]
    public void HistoryKeepsTheLast100()
    {
        var h = new ConsoleHistory(Enumerable.Range(0, 150).Select(i => $"l{i}"));
        Assert.Equal(ConsoleHistory.Limit, h.Lines.Count);
        Assert.Equal("l50", h.Lines[0]);
        h.Add("new");
        Assert.Equal(ConsoleHistory.Limit, h.Lines.Count);
        Assert.Equal("new", h.Lines[^1]);
    }

    [Fact]
    public void PipeMessagesRoundTrip()
    {
        string[] argv = ["status", "X1 \"Carbon\"", "ışık", ""];
        Assert.Equal(argv, ConsolePipe.DecodeRequest(ConsolePipe.Encode(argv)));
        var reply = new ConsoleResult(1, "satır 1\nsatır \"2\"");
        Assert.Equal(reply, ConsolePipe.DecodeReply(ConsolePipe.EncodeReply(reply)));
        Assert.DoesNotContain('\n', ConsolePipe.EncodeReply(reply));
    }

    [Fact]
    public async Task PipeReachesTheRunningCopy()
    {
        var name = $"bediz-test-cli-{Guid.NewGuid():N}";
        using var stop = new CancellationTokenSource();
        var c = Sample();
        var serving = ConsolePipe.Serve(name, argv => c.Run(argv), stop.Token);
        var first = await Task.Run(() => ConsolePipe.Send(name, ["echo", "merhaba", "dünya"]));
        Assert.Equal(new ConsoleResult(0, "merhaba dünya"), first);
        var second = await Task.Run(() => ConsolePipe.Send(name, ["nosuch"]));
        Assert.Equal(2, second?.Code);
        stop.Cancel();
        await serving;
        Assert.Null(ConsolePipe.Send($"bediz-test-nobody-{Guid.NewGuid():N}", ["help"], timeoutMs: 300));
    }
}
