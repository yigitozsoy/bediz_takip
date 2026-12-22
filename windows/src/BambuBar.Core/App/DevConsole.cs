using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace BambuBar.Core.App;

// bediz: the developer console of the tamga family (erk, kamug, yazıt have the same one). The key under Esc (Turkish-Q
// '"', scan code 41 on every layout) opens it once developer mode is on; Shift+that key turns developer mode on or off.
// The same commands run from a terminal: `bediz.exe cli <command>` hands them to the running copy over a pipe. Only
// reading, connecting and looking: no command moves the printer or stops / pauses a print.

/// <summary>The console's texts: Turkish or English after <see cref="Loc.Language"/>, kept here rather than in the
/// Mac's catalog (a developer tool, in the two languages the tamga apps speak).</summary>
public static class ConsoleText
{
    public static string T(string turkish, string english) =>
        Loc.Language.StartsWith("tr", StringComparison.OrdinalIgnoreCase) ? turkish : english;
}

public enum ConsoleKeyAction { None, ToggleDevMode, ToggleConsole, CloseConsole }

/// <summary>Which key opens the console and what a press of it does.</summary>
public static class ConsoleKeys
{
    /// <summary>The key under Esc: '"' on Turkish-Q, '`' on US, '^' on German; the same physical key everywhere.</summary>
    public const int ScanCode = 41;
    /// <summary>VK_OEM_3, for a press that came without a scan code (injected input).</summary>
    public const int VirtualKey = 0xC0;
    public const int Escape = 0x1B;

    /// <summary>The scan code of a WM_KEYDOWN's lParam (bits 16–23).</summary>
    public static int ScanCodeOf(long lParam) => (int)((lParam >> 16) & 0xFF);

    /// <summary>The key was already down (auto-repeat, bit 30).</summary>
    public static bool IsRepeat(long lParam) => ((lParam >> 30) & 1) != 0;

    public static bool IsConsoleKey(int scanCode, int virtualKey) =>
        scanCode == ScanCode || (scanCode == 0 && virtualKey == VirtualKey);

    /// <summary>
    /// What a key press does. <paramref name="ctrlOrAlt"/> (Alt Gr included) leaves the key to whatever it types;
    /// a dialog in front leaves every key alone. In a text field the key types its character, except in the
    /// console's own line while it's empty, where it closes the console.
    /// </summary>
    public static ConsoleKeyAction Decide(int scanCode, int virtualKey, bool shift, bool ctrlOrAlt, bool devMode,
        bool consoleOpen, bool inConsoleLine, bool consoleLineEmpty, bool inTextField, bool dialogOpen)
    {
        if (dialogOpen) return ConsoleKeyAction.None;
        if (virtualKey == Escape && scanCode != ScanCode) return consoleOpen ? ConsoleKeyAction.CloseConsole : ConsoleKeyAction.None;
        if (!IsConsoleKey(scanCode, virtualKey) || ctrlOrAlt) return ConsoleKeyAction.None;
        if (shift) return inTextField && !inConsoleLine ? ConsoleKeyAction.None : ConsoleKeyAction.ToggleDevMode;
        if (!devMode) return ConsoleKeyAction.None;
        if (inConsoleLine) return consoleLineEmpty ? ConsoleKeyAction.CloseConsole : ConsoleKeyAction.None;
        if (inTextField) return ConsoleKeyAction.None;
        return ConsoleKeyAction.ToggleConsole;
    }
}

/// <summary>A command's failure, shown in red (exit code 1).</summary>
public sealed class ConsoleError(string message) : Exception(message);

/// <summary>A command's answer: 0 done, 1 failed, 2 unknown command or wrong usage.</summary>
public sealed record ConsoleResult(int Code, string Text);

/// <summary>The console's commands, by name, with their help line and what Tab offers after them.</summary>
public sealed class ConsoleCommands
{
    private sealed record Entry(string Name, string Usage, Func<string> Help, Func<string[], string> Run,
        Func<IEnumerable<string>>? Pool);

    private readonly List<Entry> _entries = [];

    /// <summary>Lines that only the window's console answers (clear, exit): listed in help, done by the panel.</summary>
    public static readonly string[] PanelOnly = ["clear", "exit"];

    public ConsoleCommands()
    {
        Add("help", "help", () => ConsoleText.T("bu liste", "this list"), _ => HelpText());
    }

    public IEnumerable<string> Names => _entries.Select(e => e.Name).Concat(PanelOnly).Order(StringComparer.Ordinal);

    /// <summary>Adds a command. <paramref name="usage"/> is the line shown in help ("status [printer]");
    /// <paramref name="pool"/> lists what Tab completes its arguments with.</summary>
    public void Add(string name, string usage, Func<string> help, Func<string[], string> run,
        Func<IEnumerable<string>>? pool = null)
    {
        _entries.RemoveAll(e => e.Name == name);
        _entries.Add(new Entry(name, usage, help, run, pool));
    }

    public bool Has(string name) => _entries.Any(e => e.Name == name);

    public string HelpText()
    {
        var rows = _entries.Select(e => (e.Usage, Help: e.Help()))
            .Concat([(Usage: "clear", Help: ConsoleText.T("ekranı temizle", "clear the screen")),
                     (Usage: "exit", Help: ConsoleText.T("konsolu kapat (Esc)", "close the console (Esc)"))])
            .OrderBy(r => r.Usage, StringComparer.Ordinal).ToList();
        var width = rows.Max(r => r.Usage.Length) + 2;
        return string.Join('\n', rows.Select(r => r.Usage.PadRight(width) + r.Help));
    }

    /// <summary>Runs a typed line.</summary>
    public ConsoleResult RunLine(string line)
    {
        string[] argv;
        try { argv = Split(line); }
        catch (ConsoleError e) { return new ConsoleResult(1, e.Message); }
        return argv.Length == 0 ? new ConsoleResult(0, "") : Run(argv);
    }

    /// <summary>Runs a command already split into words (the pipe's way).</summary>
    public ConsoleResult Run(IReadOnlyList<string> argv)
    {
        if (argv.Count == 0) return new ConsoleResult(2, HelpText());
        var name = argv[0].ToLowerInvariant();
        if (_entries.FirstOrDefault(e => e.Name == name) is not { } entry)
            return new ConsoleResult(2, ConsoleText.T($"bilinmeyen komut: {argv[0]} (help)", $"unknown command: {argv[0]} (help)"));
        try { return new ConsoleResult(0, entry.Run([.. argv.Skip(1)])); }
        catch (ConsoleError e) { return new ConsoleResult(1, e.Message); }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            return new ConsoleResult(1, $"{e.GetType().Name}: {e.Message}");
        }
    }

    /// <summary>Words like a shell: spaces separate, '…' and "…" keep spaces, \" inside double quotes is a quote.
    /// Backslashes elsewhere stay (Windows paths).</summary>
    public static string[] Split(string line)
    {
        var words = new List<string>();
        var word = new StringBuilder();
        var inWord = false;
        char quote = '\0';
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (quote != '\0')
            {
                if (c == quote) { quote = '\0'; continue; }
                if (quote == '"' && c == '\\' && i + 1 < line.Length && line[i + 1] is '"' or '\\') { word.Append(line[++i]); continue; }
                word.Append(c);
                continue;
            }
            if (char.IsWhiteSpace(c))
            {
                if (inWord) { words.Add(word.ToString()); word.Clear(); inWord = false; }
                continue;
            }
            inWord = true;
            if (c is '"' or '\'') { quote = c; continue; }
            word.Append(c);
        }
        if (quote != '\0') throw new ConsoleError(ConsoleText.T("kapanmamış tırnak", "unclosed quote"));
        if (inWord) words.Add(word.ToString());
        return [.. words];
    }

    /// <summary>What Tab offers for a line: whole lines, the last word completed. One means "take it"; more mean
    /// "show these" (the panel fills in what they share).</summary>
    public IReadOnlyList<string> Complete(string line)
    {
        string[] words;
        try { words = Split(line); }
        catch (ConsoleError) { return []; }
        var fresh = line.Length == 0 || char.IsWhiteSpace(line[^1]);
        var head = fresh ? words : words[..^1];
        var stem = fresh ? "" : words[^1];
        IEnumerable<string> pool;
        if (head.Length == 0) pool = Names;
        else if (_entries.FirstOrDefault(e => e.Name == head[0].ToLowerInvariant()) is { Pool: { } p }) pool = p();
        else return [];
        var prefix = head.Length == 0 ? "" : string.Join(' ', head.Select(Quote)) + " ";
        return pool.Distinct().Where(o => o.StartsWith(stem, StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.OrdinalIgnoreCase).Select(o => prefix + Quote(o)).ToList();
    }

    /// <summary>The longest start every option shares.</summary>
    public static string CommonPrefix(IReadOnlyList<string> options)
    {
        if (options.Count == 0) return "";
        var first = options[0];
        var length = first.Length;
        foreach (var o in options.Skip(1))
        {
            var n = 0;
            while (n < length && n < o.Length && char.ToLowerInvariant(o[n]) == char.ToLowerInvariant(first[n])) n++;
            length = n;
        }
        return first[..length];
    }

    private static string Quote(string word) =>
        word.Length > 0 && !word.Any(c => char.IsWhiteSpace(c) || c is '"' or '\'') ? word
        : "\"" + word.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
}

/// <summary>The lines typed into the console, newest last; ↑ and ↓ walk them.</summary>
public sealed class ConsoleHistory
{
    public const int Limit = 100;
    private readonly List<string> _lines;
    private int _cursor;

    public ConsoleHistory(IEnumerable<string>? saved = null)
    {
        _lines = [.. (saved ?? []).Where(l => !string.IsNullOrWhiteSpace(l)).TakeLast(Limit)];
        _cursor = _lines.Count;
    }

    public IReadOnlyList<string> Lines => _lines;

    /// <summary>Remembers a line (not a repeat of the last one) and goes back to the end.</summary>
    public void Add(string line)
    {
        line = line.Trim();
        if (line.Length > 0 && (_lines.Count == 0 || _lines[^1] != line))
        {
            _lines.Add(line);
            if (_lines.Count > Limit) _lines.RemoveRange(0, _lines.Count - Limit);
        }
        _cursor = _lines.Count;
    }

    /// <summary>The older line (↑); null at the start.</summary>
    public string? Previous()
    {
        if (_cursor == 0) return _lines.Count == 0 ? null : _lines[0];
        return _lines[--_cursor];
    }

    /// <summary>The newer line (↓); "" past the newest.</summary>
    public string Next()
    {
        if (_cursor >= _lines.Count) return "";
        _cursor++;
        return _cursor == _lines.Count ? "" : _lines[_cursor];
    }
}

/// <summary>
/// `bediz.exe cli …` → the running copy: one line of JSON (the words) over a two-way pipe, one line back
/// (<c>{"code": 0, "out": "…"}</c>). The pipe is the current user's only.
/// </summary>
public static class ConsolePipe
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    public static string Encode(IEnumerable<string> argv)
    {
        var array = new JsonArray();
        foreach (var a in argv) array.Add(JsonValue.Create(a));
        return array.ToJsonString();
    }

    public static string[] DecodeRequest(string line) =>
        JsonNode.Parse(line) is JsonArray array ? [.. array.Select(n => n?.GetValue<string>() ?? "")] : [];

    public static string EncodeReply(ConsoleResult result) =>
        new JsonObject { ["code"] = result.Code, ["out"] = result.Text }.ToJsonString();

    public static ConsoleResult DecodeReply(string line) =>
        JsonNode.Parse(line) is JsonObject o
            ? new ConsoleResult(o["code"]?.GetValue<int>() ?? 1, o["out"]?.GetValue<string>() ?? "")
            : new ConsoleResult(1, "?");

    /// <summary>Sends a command to the copy listening on <paramref name="pipeName"/>; null when none answered.</summary>
    public static ConsoleResult? Send(string pipeName, IEnumerable<string> argv, int timeoutMs = 5000)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            pipe.Connect(Math.Min(timeoutMs, 2000));
            using var writer = new StreamWriter(pipe, Utf8, leaveOpen: true) { AutoFlush = true, NewLine = "\n" };
            writer.WriteLine(Encode(argv));
            using var reader = new StreamReader(pipe, Utf8, false, 4096, leaveOpen: true);
            var read = reader.ReadLineAsync();
            if (!read.Wait(timeoutMs) || read.Result is not { } line) return null;
            return DecodeReply(line);
        }
        catch (Exception e) when (e is TimeoutException or IOException or JsonException or InvalidOperationException
                                       or UnauthorizedAccessException or AggregateException)
        {
            return null;
        }
    }

    /// <summary>Answers commands until <paramref name="stop"/>; <paramref name="handle"/> runs on the pipe's thread
    /// (marshal to the UI there).</summary>
    public static Task Serve(string pipeName, Func<string[], ConsoleResult> handle, CancellationToken stop) => Task.Run(async () =>
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                await using var server = new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await server.WaitForConnectionAsync(stop);
                using var reader = new StreamReader(server, Utf8, false, 4096, leaveOpen: true);
                using var writer = new StreamWriter(server, Utf8, leaveOpen: true) { AutoFlush = true, NewLine = "\n" };
                var line = await reader.ReadLineAsync(stop);
                ConsoleResult result;
                try { result = line is null ? new ConsoleResult(2, "") : handle(DecodeRequest(line)); }
                catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException)
                {
                    result = new ConsoleResult(2, e.Message);
                }
                await writer.WriteLineAsync(EncodeReply(result));
            }
            catch (OperationCanceledException) { return; }
            catch (IOException) { /* The caller gave up: wait for the next. */ }
        }
    }, stop);
}

/// <summary>The console's settings.json keys (new in bediz 2.0; the betaMonitor* keys stay as they are).</summary>
public static class ConsoleSettings
{
    public const string DevMode = "bedizDevMode";
    public const string History = "bedizConsoleHistory";
}
