using System.Text;

namespace Scenetake;

/// <summary>
/// What each command leaves in its shell for the next one: the folder, the variables, the functions, and the
/// aliases (spec_scenario.md → Shell state across steps). Every command still runs in a shell of its own, as
/// pre, the steps, and post always have; this carries the state from one to the next, so a scenario reads like a
/// terminal session: <c>cd app</c>, then <c>npm test</c>.
/// </summary>
/// <remarks>
/// Where the shell is started as a login shell, the same script first puts the caller's PATH back, which login files may
/// have replaced (<see cref="ShellText.KeepPath"/>).
/// bash reads the state through <c>BASH_ENV</c>, and zsh through startup files that scenetake puts in
/// <c>ZDOTDIR</c>. Both save it from an EXIT trap, so the command's text, and the line numbers in its error
/// messages, stay as written. PowerShell restores the state before the command and saves it after, from a script of
/// its own (<see cref="PowerShellState"/>). The sh family gets it on the command's first line too, without functions or aliases.
/// Other shells get none: <see cref="Create"/> returns null for them. Each command has a folder of its own under a
/// private temporary folder, which holds secrets a step exported, and which <see cref="Dispose"/> removes.
/// </remarks>
internal abstract class ShellState : IDisposable
{
    private readonly string _root;
    private int _count;
    private int _detached;
    private readonly List<string> _warnings = [];
    private readonly List<KeyValuePair<string, string?>> _exports = [];
    // A prompt that fails fails at every step, and says so once.
    private readonly HashSet<string> _promptWarnings = new(StringComparer.Ordinal);

    protected ShellState(int? promptColumns)
    {
        PromptColumns = promptColumns;
        _root = Path.Combine(Path.GetTempPath(), "scenetake-state-" + Guid.NewGuid().ToString("N"));
        // The state holds what the steps exported, tokens included, so only the user may read it.
        if (OperatingSystem.IsWindows())
            Directory.CreateDirectory(_root);
        else
            Directory.CreateDirectory(_root, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    /// <summary>
    /// The state for the shell <paramref name="fileName"/>, or null when scenetake cannot carry state in that shell.
    /// <paramref name="promptColumns"/> turns on <c>settings.shell-prompt</c>: each command ends by drawing the shell's
    /// own prompt (<see cref="Prompt"/>), and bash and zsh draw it that many columns wide.
    /// </summary>
    internal static ShellState? Create(string fileName, bool isPowerShell, int? promptColumns = null)
    {
        if (isPowerShell)
            return new PowerShellState(promptColumns);

        var name = Path.GetFileName(fileName);
        if (OperatingSystem.IsWindows())
        {
            if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                name = name[..^4];
            name = name.ToLowerInvariant();
        }

        return name switch
        {
            "bash" => new BashState(promptColumns),
            "zsh" => new ZshState(promptColumns),
            // A shell started as sh reads no BASH_ENV even when it is bash, as /bin/sh is on macOS.
            "sh" or "dash" or "ash" or "ksh" or "ksh93" or "mksh" => new PosixShellState(),
            _ => null,
        };
    }

    /// <summary>False for a shell that carries the folder and the variables only.</summary>
    internal virtual bool CarriesFunctionsAndAliases => true;

    /// <summary>
    /// The PATH scenetake was started with, which the commands get whatever the login files set. Null on Windows, where
    /// Git Bash's login files put its own tools in front of Windows's of the same name, such as find and sort.
    /// </summary>
    private protected string? CallerPath { get; } = OperatingSystem.IsWindows() ? null : Environment.GetEnvironmentVariable("PATH");

    /// <summary>Whether each command ends by drawing the shell's prompt (<see cref="Prompt"/>).</summary>
    internal bool DrawsPrompt => PromptColumns is not null;

    /// <summary>
    /// The width that bash's and zsh's prompts see in <c>COLUMNS</c> when the shell has none, or null when the shell
    /// draws no prompt. PowerShell uses only whether it is set.
    /// </summary>
    private protected int? PromptColumns { get; }

    /// <summary>
    /// The prompt the shell drew when the last command that carried its state ended, as the shell wrote it, for the
    /// next command. Null while the shell draws none: bash and zsh start without the login files' prompt and draw once
    /// PS1 is set, by a step or by PROMPT_COMMAND or a precmd hook. PowerShell draws once the prompt function differs
    /// from the one it starts with.
    /// </summary>
    internal string? Prompt { get; private protected set; }

    /// <summary>
    /// The folder the last command that carried its state ended in, as the shell wrote it (Git Bash writes
    /// <c>/c/Users/...</c>). The next command starts there. Null until a command has carried its state.
    /// </summary>
    internal string? Folder { get; private protected set; }

    /// <summary>
    /// False when the last command removed <see cref="Folder"/> while in it: the next command cannot return there and
    /// starts where the first one did. The shell tells, since a Git Bash path such as <c>/tmp/x</c> has no Windows path
    /// to look up.
    /// </summary>
    internal bool FolderExists { get; private protected set; } = true;

    /// <summary>The command to start in place of <paramref name="command"/>, and the variables to add to its environment.</summary>
    internal PreparedCommand Prepare(string command)
    {
        var folder = Path.Combine(_root, (++_count).ToString(System.Globalization.CultureInfo.InvariantCulture));
        Directory.CreateDirectory(folder);
        return Prepare(command, folder);
    }

    /// <summary>
    /// Like <see cref="Prepare"/>, for a command that keeps running while the next ones start (<c>background: true</c>):
    /// it gets the state so far, and what it changes is never taken. Its folder stays until <see cref="Dispose"/>,
    /// because the shell reads its scripts when it starts and writes its state when it ends.
    /// </summary>
    internal PreparedCommand PrepareDetached(string command)
    {
        var folder = Path.Combine(_root, "background-" + (++_detached).ToString(System.Globalization.CultureInfo.InvariantCulture));
        Directory.CreateDirectory(folder);
        return Prepare(command, folder);
    }

    /// <summary>
    /// Takes the state the command left. <paramref name="keep"/> is false for a command that scenetake stopped
    /// (<c>timeout</c>): its state is dropped, so a stopped step never changes what the next one sees.
    /// </summary>
    internal void Complete(bool keep)
    {
        var folder = Path.Combine(_root, _count.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (!Directory.Exists(folder))
            return;

        try
        {
            ReadWarnings(folder, _warnings);
            ReadPromptWarnings(folder);
            if (keep)
                Take(folder, _exports);
        }
        catch (IOException ex)
        {
            _warnings.Add($"could not read the shell state: {ex.Message}");
        }
        finally
        {
            TryDelete(folder);
        }
    }

    /// <summary>Environment variables that the last commands set or changed, for <see cref="SecretMasker.Learn"/>. Cleared by the call.</summary>
    internal List<KeyValuePair<string, string?>> TakeExports()
    {
        var exports = new List<KeyValuePair<string, string?>>(_exports);
        _exports.Clear();
        return exports;
    }

    /// <summary>Problems restoring the state, such as a folder that a step removed. Cleared by the call.</summary>
    internal List<string> TakeWarnings()
    {
        var warnings = new List<string>(_warnings);
        _warnings.Clear();
        return warnings;
    }

    public void Dispose() => TryDelete(_root);

    protected abstract PreparedCommand Prepare(string command, string folder);

    /// <summary>Reads what the command saved in <paramref name="folder"/> and makes it the state for the next command.</summary>
    protected abstract void Take(string folder, List<KeyValuePair<string, string?>> exports);

    /// <summary>Lines the restore wrote to <c>restore.err</c>: what it could not restore.</summary>
    private static void ReadWarnings(string folder, List<string> warnings)
    {
        var path = Path.Combine(folder, "restore.err");
        if (!File.Exists(path))
            return;

        foreach (var line in File.ReadAllLines(path))
        {
            if (!string.IsNullOrWhiteSpace(line))
                warnings.Add(line.Trim());
        }
    }

    /// <summary>
    /// What kept the shell from drawing its prompt: <c>prompt.err</c> holds why a prompt failed, and
    /// <c>prompt.old</c> the version of a bash too old to draw PS1. Each says so once.
    /// </summary>
    private void ReadPromptWarnings(string folder)
    {
        var errors = Path.Combine(folder, "prompt.err");
        if (File.Exists(errors))
        {
            foreach (var line in File.ReadAllLines(errors))
            {
                if (!string.IsNullOrWhiteSpace(line) && _promptWarnings.Add(line.Trim()))
                    _warnings.Add(line.Trim());
            }
        }

        var old = Path.Combine(folder, "prompt.old");
        if (File.Exists(old) && _promptWarnings.Add("old"))
            _warnings.Add($"settings.shell-prompt draws PS1 with bash 4.4 or later, and this is bash {File.ReadAllText(old).Trim()}: the steps show settings.prompt. Give the path of a newer bash in shell, or use zsh.");
    }

    /// <summary>The prompt the command drew in <paramref name="folder"/>, or null when it drew none.</summary>
    private protected static string? ReadPrompt(string folder)
    {
        var path = Path.Combine(folder, "final.prompt");
        return File.Exists(path) ? File.ReadAllText(path, new UTF8Encoding(false)) : null;
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A command that still runs may hold a file; the folder is in the temporary folder.
        }
    }

    /// <summary>A path for a shell script: Git Bash reads <c>C:/x</c>, and every shell reads forward slashes.</summary>
    protected static string ScriptPath(string path) => OperatingSystem.IsWindows() ? path.Replace('\\', '/') : path;
}

/// <summary>The command to start, with its text changed or not, and the variables to add to its environment.</summary>
internal readonly record struct PreparedCommand(string Command, Dictionary<string, string?>? Environment);

/// <summary>
/// bash: a script that bash reads through <c>BASH_ENV</c> after its login files, before the command. It restores
/// the state, notes the shell as the login files left it, and sets an EXIT trap that writes the shell's variables,
/// functions, aliases, and folder. The difference from the noted shell is the state for the next command, so the
/// state is what the steps changed, never what the login files set.
/// </summary>
internal sealed class BashState(int? promptColumns) : ShellState(promptColumns)
{
    // The restore statements for the next command, cumulative since pre's first command.
    private string _restore = "";
    private readonly string? _userBashEnv = Environment.GetEnvironmentVariable("BASH_ENV");

    protected override PreparedCommand Prepare(string command, string folder)
    {
        var script = Path.Combine(folder, "restore.sh");
        File.WriteAllText(script, BuildScript(_restore, PromptColumns, CallerPath), new UTF8Encoding(false));
        return new PreparedCommand(command, new(StringComparer.Ordinal)
        {
            ["BASH_ENV"] = ScriptPath(script),
            ["__SCENETAKE_STATE_DIR"] = ScriptPath(folder),
            ["__SCENETAKE_USER_BASH_ENV"] = _userBashEnv ?? "",
        });
    }

    protected override void Take(string folder, List<KeyValuePair<string, string?>> exports)
    {
        string Read(string name) => File.ReadAllText(Path.Combine(folder, name));
        // No final.pwd: the EXIT trap did not run, because the command replaced the shell (exec) or set its own
        // EXIT trap. The state stays as it was.
        if (!File.Exists(Path.Combine(folder, "final.pwd")) || !File.Exists(Path.Combine(folder, "base.vars")))
            return;

        Folder = Read("final.pwd");
        FolderExists = !File.Exists(Path.Combine(folder, "final.gone"));
        Prompt = ReadPrompt(folder);
        _restore = BashDump.BuildRestore(
            Read("base.vars"), Read("final.vars"),
            Read("base.funcs"), Read("final.funcs"),
            Read("base.alias"), Read("final.alias"),
            Folder,
            exports);
    }

    /// <summary>
    /// The script bash reads through BASH_ENV. Every line keeps quiet: what bash prints here would be recorded. With
    /// <paramref name="promptColumns"/>, the EXIT trap draws the prompt first (<see cref="DrawPromptFunction"/>).
    /// </summary>
    internal static string BuildScript(string restore, int? promptColumns = null, string? callerPath = null)
    {
        var script = new StringBuilder();
        script.Append("# Written by scenetake: the state of the commands before this one (ShellState.cs).\n");
        script.Append("__scenetake_dir=$__SCENETAKE_STATE_DIR\n");
        // Before the caller's own BASH_ENV, which may add to PATH.
        script.Append(ShellText.KeepPath(callerPath));
        // Children do not read this file: a bash script that the command runs gets the BASH_ENV of the caller, if any.
        script.Append("if [ -n \"$__SCENETAKE_USER_BASH_ENV\" ]; then BASH_ENV=$__SCENETAKE_USER_BASH_ENV; else unset BASH_ENV; fi\n");
        script.Append("unset __SCENETAKE_STATE_DIR __SCENETAKE_USER_BASH_ENV\n");
        script.Append("if [ -n \"${BASH_ENV-}\" ]; then . \"$BASH_ENV\"; fi\n");
        // bash 3, macOS's /bin/bash, writes `declare -p` without names as NAME=value, without the attributes, so it
        // gets each name. The loop runs in a subshell, which has every variable of the shell.
        script.Append("__scenetake_vars() { if (( BASH_VERSINFO[0] > 3 )); then builtin declare -p; else builtin compgen -v | while IFS= builtin read -r __scenetake_name; do builtin declare -p \"$__scenetake_name\"; done; fi; }\n");
        // The shell as the login files left it. The state is the difference from it.
        // Git Bash's login files set a PS1 even in a shell that runs a command, and Linux's set none. Without the login
        // files' prompt, a scenario's prompt is the same on every machine, and names nothing of the author's setup. One
        // that a login file made readonly stays, and fails the unset, which set -e from the login files must not turn
        // into an exit.
        if (promptColumns is not null)
            script.Append("builtin unset PS1 PROMPT_COMMAND 2>/dev/null || :\n");
        script.Append("{ __scenetake_vars >|\"$__scenetake_dir/base.vars\"; builtin declare -f >|\"$__scenetake_dir/base.funcs\"; builtin alias -p >|\"$__scenetake_dir/base.alias\"; } 2>/dev/null\n");
        if (promptColumns is { } columns)
            script.Append(DrawPromptFunction(columns));

        // In a || list, set -e from the caller's BASH_ENV does not stop the shell at a statement that fails.
        script.Append("{\n").Append(restore).Append(":\n} 2>>\"$__scenetake_dir/restore.err\" || :\n");
        // The prompt is drawn before the dumps, so what PROMPT_COMMAND changes goes on to the next command, as it does
        // between two commands in a terminal.
        script.Append("__scenetake_save() { ").Append(promptColumns is null ? "" : "__scenetake_prompt \"$?\" || :; ")
            .Append("{ __scenetake_vars >|\"$__scenetake_dir/final.vars\"; builtin declare -f >|\"$__scenetake_dir/final.funcs\"; builtin alias -p >|\"$__scenetake_dir/final.alias\"; builtin printf '%s' \"$PWD\" >|\"$__scenetake_dir/final.pwd\"; builtin test -d \"$PWD\" || : >|\"$__scenetake_dir/final.gone\"; } 2>/dev/null; }\n");
        // set -x in a step would trace the save into the recording, so the trap drops its stderr.
        script.Append("builtin trap '{ __scenetake_save; } 2>/dev/null' EXIT\n");
        return script.ToString();
    }

    /// <summary>
    /// <c>__scenetake_prompt</c>, which draws the prompt into <c>final.prompt</c> as bash draws it after a command:
    /// each PROMPT_COMMAND runs with <c>$?</c> as the command left it, then PS1 is expanded with <c>${PS1@P}</c>. It
    /// draws nothing while PS1 is empty after PROMPT_COMMAND, as with a hook that only sets a window title. A bash older
    /// than 4.4, which has no <c>@P</c>, writes its version to <c>prompt.old</c> instead.
    /// </summary>
    /// <remarks>
    /// The trap calls it in a <c>||</c> list, where <c>set -e</c> stops nothing, and nounset is turned off inside: an
    /// unset variable in PS1 would end the shell before the state is saved. Everything the prompt prints is dropped,
    /// because the command's output is still being recorded. A shell without a terminal has no COLUMNS, and gets the
    /// scenario's width.
    /// </remarks>
    private static string DrawPromptFunction(int columns) =>
        "__scenetake_status() { return \"$1\"; }\n" +
        "__scenetake_prompt() {\n" +
        "  [[ -n ${PS1-}${PROMPT_COMMAND[*]-} ]] || return 0\n" +
        "  if (( BASH_VERSINFO[0] * 100 + BASH_VERSINFO[1] < 404 )); then builtin printf '%s' \"$BASH_VERSION\" >|\"$__scenetake_dir/prompt.old\"; return; fi\n" +
        "  builtin local -; builtin set +u\n" +
        // `builtin local` takes its words as a command does, split at spaces, so no value here may hold one.
        $"  builtin local __scenetake_s=$1 __scenetake_c __scenetake_e; builtin local -x COLUMNS=$(( ${{COLUMNS:-0}} > 0 ? COLUMNS : {columns} ))\n" +
        // bash runs every element of a PROMPT_COMMAND array from 5.1 on, and before that only the first.
        "  if (( BASH_VERSINFO[0] * 100 + BASH_VERSINFO[1] >= 501 )); then __scenetake_c=(\"${PROMPT_COMMAND[@]}\"); else __scenetake_c=(\"${PROMPT_COMMAND-}\"); fi\n" +
        "  {\n" +
        "    for __scenetake_e in \"${__scenetake_c[@]}\"; do __scenetake_status \"$__scenetake_s\"; builtin eval \"$__scenetake_e\"; done\n" +
        "    if [[ -n ${PS1-} ]]; then __scenetake_status \"$__scenetake_s\"; builtin printf '%s' \"${PS1@P}\" >|\"$__scenetake_dir/final.prompt\"; fi\n" +
        "  } </dev/null >/dev/null 2>&1\n" +
        "}\n";
}

/// <summary>
/// Reads the dumps of <c>declare -p</c>, <c>declare -f</c>, and <c>alias -p</c>, and writes the statements that make
/// a fresh shell look like the saved one.
/// </summary>
internal static class BashDump
{
    // Variables that bash changes by itself, or that belong to the shell rather than to the steps. A step that sets
    // one of them does not pass it on.
    private static readonly HashSet<string> SkippedVariables = new(StringComparer.Ordinal)
    {
        "BASH", "BASHOPTS", "BASHPID", "BASH_ENV", "COLUMNS", "DIRSTACK", "EPOCHREALTIME", "EPOCHSECONDS", "EUID",
        "FUNCNAME", "GROUPS", "HISTCMD", "LINENO", "LINES", "OPTARG", "OPTIND", "PIPESTATUS", "PPID", "PWD", "RANDOM",
        "SECONDS", "SHELLOPTS", "SHLVL", "SRANDOM", "UID", "_",
    };

    internal static bool IsSkippedVariable(string name) =>
        SkippedVariables.Contains(name)
        || name.StartsWith("BASH_", StringComparison.Ordinal)
        || name.StartsWith("COMP_", StringComparison.Ordinal)
        || name.StartsWith("__scenetake", StringComparison.Ordinal);

    /// <summary>
    /// The statements that restore what changed between the base dumps (the shell after its login files) and the
    /// final ones (the shell at exit), in the order they must run: the folder, the variables, the functions, then
    /// the aliases. Exported variables that changed are added to <paramref name="exports"/>.
    /// </summary>
    internal static string BuildRestore(
        string baseVars, string finalVars,
        string baseFunctions, string finalFunctions,
        string baseAliases, string finalAliases,
        string folder,
        List<KeyValuePair<string, string?>> exports)
    {
        var restore = new StringBuilder();
        // An absolute folder, so CDPATH is not searched and cd prints nothing. A folder a later step removed is
        // reported instead of failing in silence.
        restore.Append("builtin cd -- ").Append(Quote(folder)).Append(" || builtin printf '%s\\n' ")
            .Append(Quote($"could not return to {folder}: it no longer exists or cannot be entered")).Append(" >&2\n");

        var before = SplitDeclarations(baseVars);
        var after = SplitDeclarations(finalVars);
        foreach (var (name, statement) in after)
        {
            if (IsSkippedVariable(name) || (before.TryGetValue(name, out var old) && old == statement))
                continue;
            restore.Append(statement).Append('\n');
            if (IsExported(statement))
                exports.Add(new(name, ScalarValue(statement)));
        }

        foreach (var name in before.Keys)
        {
            if (!after.ContainsKey(name) && !IsSkippedVariable(name))
                restore.Append("builtin unset -v ").Append(name).Append('\n');
        }

        var functionsBefore = SplitFunctions(baseFunctions);
        var functionsAfter = SplitFunctions(finalFunctions);
        foreach (var (name, body) in functionsAfter)
        {
            if (!name.StartsWith("__scenetake", StringComparison.Ordinal) && (!functionsBefore.TryGetValue(name, out var old) || old != body))
                restore.Append(body).Append('\n');
        }

        foreach (var name in functionsBefore.Keys)
        {
            if (!functionsAfter.ContainsKey(name))
                restore.Append("builtin unset -f ").Append(name).Append('\n');
        }

        var aliasesBefore = SplitAliases(baseAliases);
        var aliasesAfter = SplitAliases(finalAliases);
        var stepAlias = false;
        foreach (var (name, line) in aliasesAfter)
        {
            if (!aliasesBefore.TryGetValue(name, out var old) || old != line)
            {
                restore.Append(line).Append('\n');
                stepAlias = true;
            }
        }

        foreach (var name in aliasesBefore.Keys)
        {
            if (!aliasesAfter.ContainsKey(name))
                restore.Append("builtin unalias ").Append(Quote(name)).Append('\n');
        }

        // A shell that runs a command expands aliases only when told to. Only an alias a step defined turns that on,
        // and then only the steps' aliases expand: the login files' own are removed first. Git Bash's login files
        // define ls (ls -F --color=auto) and, in a terminal, node as winpty node.exe, which fails without a console
        // ("stdin is not a tty"). A command keeps running as it did before a step defined an alias. A login alias
        // that a step redefined is the step's, and stays.
        if (stepAlias)
        {
            foreach (var (name, line) in aliasesAfter)
            {
                if (aliasesBefore.TryGetValue(name, out var old) && old == line)
                    restore.Append("builtin unalias ").Append(Quote(name)).Append('\n');
            }

            restore.Append("builtin shopt -s expand_aliases\n");
        }

        return restore.ToString();
    }

    /// <summary>
    /// The statements of a <c>declare -p</c> dump by variable name. A statement ends at a line break outside quotes:
    /// bash 5.2 writes a value with a line break as <c>$'a\nb'</c>, but bash 3.2 writes the break inside double quotes.
    /// </summary>
    internal static Dictionary<string, string> SplitDeclarations(string dump)
    {
        var statements = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var statement in ShellText.SplitStatements(dump))
        {
            if (DeclarationName(statement) is { } name)
                statements[name] = statement;
        }

        return statements;
    }

    /// <summary>The variable a <c>declare</c> statement sets: <c>declare -x PATH="..."</c> gives PATH. Null for another line.</summary>
    internal static string? DeclarationName(string statement)
    {
        if (!statement.StartsWith("declare ", StringComparison.Ordinal))
            return null;

        var rest = statement.AsSpan(8);
        // The options, such as -x, -ar, or --.
        while (rest.Length > 0 && rest[0] == '-')
        {
            var space = rest.IndexOf(' ');
            if (space < 0)
                return null;
            rest = rest[(space + 1)..];
        }

        var end = rest.IndexOfAny('=', ' ');
        var name = (end < 0 ? rest : rest[..end]).ToString();
        return name.Length > 0 ? name : null;
    }

    private static bool IsExported(string statement)
    {
        var options = statement.AsSpan(8);
        return options.Length > 1 && options[0] == '-' && options[..Math.Max(options.IndexOf(' '), 0)].Contains('x');
    }

    /// <summary>The value of a scalar <c>declare</c> statement, unquoted, or null for an array or no value.</summary>
    internal static string? ScalarValue(string statement)
    {
        var equals = statement.IndexOf('=');
        if (equals < 0 || equals + 1 >= statement.Length)
            return null;

        var value = statement.AsSpan(equals + 1);
        if (value[0] == '(')
            return null;

        var text = new StringBuilder(value.Length);
        if (value[0] == '"')
        {
            for (var i = 1; i < value.Length && value[i] != '"'; i++)
            {
                if (value[i] == '\\' && i + 1 < value.Length && value[i + 1] is '"' or '\\' or '$' or '`' or '\n')
                    i++;
                text.Append(value[i]);
            }

            return text.ToString();
        }

        if (value.StartsWith("$'"))
        {
            for (var i = 2; i < value.Length && value[i] != '\''; i++)
            {
                if (value[i] != '\\' || i + 1 >= value.Length)
                {
                    text.Append(value[i]);
                    continue;
                }

                i++;
                text.Append(value[i] switch
                {
                    'n' => '\n', 't' => '\t', 'r' => '\r', 'e' or 'E' => '\u001b', 'a' => '\a', 'b' => '\b', 'f' => '\f', 'v' => '\v',
                    _ => value[i],
                });
            }

            return text.ToString();
        }

        if (value[0] == '\'')
        {
            var close = value[1..].IndexOf('\'');
            return close < 0 ? value[1..].ToString() : value[1..(close + 1)].ToString();
        }

        return value.ToString();
    }

    /// <summary>
    /// The functions of a <c>declare -f</c> dump by name. bash writes each as <c>name () </c>, then its body, which ends
    /// with <c>}</c> alone on a line, then <c>declare -fx name</c> when it is exported.
    /// </summary>
    internal static Dictionary<string, string> SplitFunctions(string dump)
    {
        var functions = new Dictionary<string, string>(StringComparer.Ordinal);
        string? name = null;
        var body = new StringBuilder();
        foreach (var raw in dump.Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw;
            if (name is null)
            {
                if (line.StartsWith("declare -f", StringComparison.Ordinal))
                {
                    // `declare -fx name` after a body: the function is exported.
                    var exported = DeclarationName(line);
                    if (exported is not null && functions.TryGetValue(exported, out var text))
                        functions[exported] = text + "\n" + line;
                    continue;
                }

                // A name holds no space, so the header's only space is the one before "()".
                var header = line.TrimEnd();
                if (header.Length > 3 && header.EndsWith(" ()", StringComparison.Ordinal) && header.IndexOf(' ') == header.Length - 3)
                {
                    name = header[..^3];
                    body.Clear().Append(line);
                }

                continue;
            }

            body.Append('\n').Append(line);
            if (line == "}")
            {
                functions[name] = body.ToString();
                name = null;
            }
        }

        return functions;
    }

    /// <summary>The aliases of an <c>alias -p</c> dump by name. A value with a line break continues on the next lines.</summary>
    internal static Dictionary<string, string> SplitAliases(string dump)
    {
        var aliases = new Dictionary<string, string>(StringComparer.Ordinal);
        string? name = null;
        foreach (var raw in dump.Replace("\r\n", "\n").Split('\n'))
        {
            if (raw.StartsWith("alias ", StringComparison.Ordinal))
            {
                var equals = raw.IndexOf('=');
                name = equals > 6 ? raw[6..equals] : null;
                if (name is not null)
                    aliases[name] = raw;
                continue;
            }

            if (name is not null && raw.Length > 0)
                aliases[name] += "\n" + raw;
        }

        return aliases;
    }

    /// <summary>A bash word for <paramref name="text"/>: single quotes, with each quote in it written as <c>'\''</c>.</summary>
    internal static string Quote(string text) => "'" + text.Replace("'", "'\\''") + "'";
}

/// <summary>Reads what shells print for reinput: <c>declare -p</c>, <c>typeset -p</c>, <c>set</c>, <c>export -p</c>.</summary>
internal static class ShellText
{
    /// <summary>
    /// The statements that put <paramref name="callerPath"/> back as PATH after the login files, with the folders that
    /// only they have after it. They read the same in bash, zsh, and the sh family, before the state is noted, so the
    /// PATH is part of the fresh shell and not of what the steps changed. Empty without a path.
    /// </summary>
    /// <remarks>
    /// Debian's /etc/profile replaces PATH, so a tool in a virtual environment, or in the PATH that a container image
    /// sets, was not found. macOS's path_helper puts the system folders in front of it. Each assignment is tried in a
    /// subshell first: one to a PATH that a login file made readonly would end the script. An empty entry, which stands
    /// for the current folder, is not taken from the login files.
    /// </remarks>
    internal static string KeepPath(string? callerPath)
    {
        if (string.IsNullOrEmpty(callerPath))
            return "";

        return "__scenetake_path() {\n" +
            "  __scenetake_new=$1\n" +
            "  __scenetake_rest=${PATH-}:\n" +
            "  while [ -n \"$__scenetake_rest\" ]; do\n" +
            "    __scenetake_entry=${__scenetake_rest%%:*}\n" +
            "    __scenetake_rest=${__scenetake_rest#*:}\n" +
            "    if [ -n \"$__scenetake_entry\" ]; then\n" +
            "      case \":${__scenetake_new}:\" in\n" +
            "        *\":${__scenetake_entry}:\"*) ;;\n" +
            "        *) __scenetake_new=${__scenetake_new}:${__scenetake_entry} ;;\n" +
            "      esac\n" +
            "    fi\n" +
            "  done\n" +
            "  if [ \"$__scenetake_new\" != \"${PATH-}\" ] && (PATH=$__scenetake_new) 2>/dev/null; then PATH=$__scenetake_new; export PATH; fi\n" +
            "}\n" +
            "__scenetake_path " + BashDump.Quote(callerPath) + "\n" +
            "unset -f __scenetake_path\n" +
            "unset __scenetake_new __scenetake_rest __scenetake_entry\n";
    }

    /// <summary>
    /// The statements of a dump. A statement ends at a line break outside quotes: dash writes a value with a line
    /// break inside single quotes, and bash 3.2 inside double quotes.
    /// </summary>
    internal static List<string> SplitStatements(string dump)
    {
        var statements = new List<string>();
        var start = 0;
        var quote = '\0';
        for (var i = 0; i <= dump.Length; i++)
        {
            if (i < dump.Length)
            {
                var c = dump[i];
                if (quote == '\0')
                {
                    if (c == '\\')
                    {
                        i++;
                        continue;
                    }

                    if (c is '"' or '\'')
                    {
                        // $'...' takes backslash escapes, as "..." does; a plain '...' takes none.
                        quote = c == '\'' && i > 0 && dump[i - 1] == '$' ? '$' : c;
                        continue;
                    }

                    if (c != '\n')
                        continue;
                }
                else
                {
                    if (c == '\\' && quote is '"' or '$')
                    {
                        i++;
                        continue;
                    }

                    if ((quote == '"' && c == '"') || (quote is '\'' or '$' && c == '\''))
                        quote = '\0';
                    continue;
                }
            }

            var statement = dump[start..Math.Min(i, dump.Length)].TrimEnd('\r');
            start = i + 1;
            if (statement.Length > 0)
                statements.Add(statement);
        }

        return statements;
    }

    /// <summary>Where the word that starts at <paramref name="start"/> ends: at the next space outside quotes, or at the end.</summary>
    internal static int WordEnd(string text, int start)
    {
        var quote = '\0';
        for (var i = start; i < text.Length; i++)
        {
            var c = text[i];
            if (quote == '\0')
            {
                if (c == ' ')
                    return i;
                if (c == '\\')
                    i++;
                else if (c is '"' or '\'')
                    quote = c == '\'' && i > 0 && text[i - 1] == '$' ? '$' : c;
            }
            else if (c == '\\' && quote is '"' or '$')
            {
                i++;
            }
            else if ((quote == '"' && c == '"') || (quote is '\'' or '$' && c == '\''))
            {
                quote = '\0';
            }
        }

        return text.Length;
    }

    /// <summary>
    /// The text a shell word stands for. The word may join quoted parts, as the shells write a quote in a value:
    /// <c>'it'\''s'</c> (bash, mksh, zsh), <c>'it'"'"'s'</c> (dash), <c>$'it\'s'</c> (ksh93).
    /// </summary>
    internal static string Unquote(ReadOnlySpan<char> word)
    {
        var text = new StringBuilder(word.Length);
        for (var i = 0; i < word.Length; i++)
        {
            var c = word[i];
            if (c == '\'')
            {
                var close = word[(i + 1)..].IndexOf('\'');
                var end = close < 0 ? word.Length : i + 1 + close;
                text.Append(word[(i + 1)..end]);
                i = end;
            }
            else if (c == '$' && i + 1 < word.Length && word[i + 1] == '\'')
            {
                for (i += 2; i < word.Length && word[i] != '\''; i++)
                {
                    if (word[i] != '\\' || i + 1 >= word.Length)
                    {
                        text.Append(word[i]);
                        continue;
                    }

                    i++;
                    text.Append(word[i] switch
                    {
                        'n' => '\n', 't' => '\t', 'r' => '\r', 'e' or 'E' => '\u001b', 'a' => '\a', 'b' => '\b', 'f' => '\f', 'v' => '\v',
                        _ => word[i],
                    });
                }
            }
            else if (c == '"')
            {
                for (i++; i < word.Length && word[i] != '"'; i++)
                {
                    if (word[i] == '\\' && i + 1 < word.Length && word[i + 1] is '"' or '\\' or '$' or '`' or '\n')
                        i++;
                    text.Append(word[i]);
                }
            }
            else if (c == '\\' && i + 1 < word.Length)
            {
                i++;
                text.Append(word[i]);
            }
            else
            {
                text.Append(c);
            }
        }

        return text.ToString();
    }

    /// <summary>The value of a <c>name=value</c> word or statement, unquoted, or null for none or an array.</summary>
    internal static string? AssignedValue(string statement)
    {
        var equals = statement.IndexOf('=');
        if (equals < 0)
            return null;

        var value = statement.AsSpan(equals + 1);
        return value.Length > 0 && value[0] == '(' ? null : Unquote(value);
    }

    /// <summary>True for a shell variable name: a letter or <c>_</c>, then letters, digits, and <c>_</c>.</summary>
    internal static bool IsName(ReadOnlySpan<char> name)
    {
        if (name.Length == 0 || !(char.IsAsciiLetter(name[0]) || name[0] == '_'))
            return false;

        foreach (var c in name)
        {
            if (!(char.IsAsciiLetterOrDigit(c) || c == '_'))
                return false;
        }

        return true;
    }
}

/// <summary>
/// zsh: scenetake points <c>ZDOTDIR</c> at the command's folder, which holds startup files of its own. Each one reads
/// the user's file of the same name, with the user's ZDOTDIR, then points ZDOTDIR back, so zsh comes back for the next
/// one. After the last, <c>finish.zsh</c> notes the shell, restores the state, and sets an EXIT trap that saves it, as
/// bash's script does. The restore comes after every login file because macOS's /etc/zprofile runs path_helper, which
/// puts the system folders first in PATH again.
/// </summary>
internal sealed class ZshState(int? promptColumns) : ShellState(promptColumns)
{
    // The restore statements for the next command, cumulative since pre's first command.
    private string _restore = "";
    private readonly string? _userZdotdir = Environment.GetEnvironmentVariable("ZDOTDIR");

    protected override PreparedCommand Prepare(string command, string folder)
    {
        foreach (var (name, text) in BuildFiles(ScriptPath(folder), _userZdotdir, _restore, PromptColumns, CallerPath))
            File.WriteAllText(Path.Combine(folder, name), text, new UTF8Encoding(false));
        return new PreparedCommand(command, new(StringComparer.Ordinal) { ["ZDOTDIR"] = ScriptPath(folder) });
    }

    protected override void Take(string folder, List<KeyValuePair<string, string?>> exports)
    {
        string Read(string name) => File.ReadAllText(Path.Combine(folder, name));
        string ReadOptional(string name) => File.Exists(Path.Combine(folder, name)) ? Read(name) : "";
        // No final.pwd: the EXIT trap did not run (exec, or the command's own EXIT trap). The state stays as it was.
        if (!File.Exists(Path.Combine(folder, "final.pwd")) || !File.Exists(Path.Combine(folder, "base.vars")))
            return;

        Folder = Read("final.pwd");
        FolderExists = !File.Exists(Path.Combine(folder, "final.gone"));
        Prompt = ReadPrompt(folder);
        _restore = ZshDump.BuildRestore(
            Read("base.vars"), Read("final.vars"),
            Read("base.funcs"), Read("final.funcs"),
            Read("base.alias"), Read("final.alias"),
            ReadOptional("base.opts"), ReadOptional("final.opts"),
            Folder,
            exports,
            ReadOptional("base.styles"), ReadOptional("final.styles"));
    }

    /// <summary>
    /// The startup files in the command's folder. zsh reads .zshenv, then for a login shell .zprofile and .zlogin,
    /// each from ZDOTDIR. A file that turns off the rcs option, or a shell that is not a login shell, as on Windows,
    /// ends the chain early: the state is restored there instead. Every line keeps quiet: what zsh prints here would
    /// be recorded.
    /// </summary>
    internal static List<(string Name, string Text)> BuildFiles(string folder, string? userZdotdir, string restore, int? promptColumns = null, string? callerPath = null)
    {
        // A user file reads ZDOTDIR as zsh gives it: unset, or the value scenetake started with.
        var user = string.IsNullOrEmpty(userZdotdir) ? "builtin unset ZDOTDIR\n" : "ZDOTDIR=" + BashDump.Quote(userZdotdir) + "\n";
        const string Back = "if [[ -n $__scenetake_zdotdir ]]; then ZDOTDIR=$__scenetake_zdotdir; else builtin unset ZDOTDIR; fi\n";
        const string Away = "__scenetake_zdotdir=${ZDOTDIR-}; ZDOTDIR=$__scenetake_dir";
        const string Finish = "builtin source -- \"$__scenetake_dir/finish.zsh\"";
        static string ReadUser(string file) => $"if [[ -r ${{ZDOTDIR:-$HOME}}/{file} ]]; then builtin source -- \"${{ZDOTDIR:-$HOME}}/{file}\"; fi\n";

        var zshenv = "# Written by scenetake: zsh reads this in place of your .zshenv, and the next startup files from here too (ShellState.cs).\n" +
                     "__scenetake_dir=" + BashDump.Quote(folder) + "\n" +
                     user +
                     ReadUser(".zshenv") +
                     $"if [[ -o login && -o rcs ]]; then {Away}; else {Finish}; fi\n";
        var zprofile = "# Written by scenetake: reads your .zprofile (ShellState.cs).\n" +
                       Back +
                       ReadUser(".zprofile") +
                       $"if [[ -o rcs ]]; then {Away}; else {Finish}; fi\n";
        var zlogin = "# Written by scenetake: reads your .zlogin, then restores the state (ShellState.cs).\n" +
                     Back +
                     ReadUser(".zlogin") +
                     Finish + "\n";

        var finish = new StringBuilder();
        finish.Append("# Written by scenetake: the state of the commands before this one (ShellState.cs).\n");
        finish.Append("builtin unset __scenetake_zdotdir\n");
        finish.Append(ShellText.KeepPath(callerPath));
        // The dumps run with zsh's own options, whatever the steps set. Both run in this function, so both write
        // the global variables as typeset -g, and argv is the function's. The options that prompt expansion reads
        // are noted before emulate sets zsh's own.
        // The bodies are quoted as $'...' (qqqq), which the restore assigns as they are. With (q), an unquoted body in an
        // assignment still gets filename expansion after each colon: ${patches:="patches"} in vcs_info read as =command,
        // was not found, and ended the restore.
        finish.Append("__scenetake_dump() {\n");
        finish.Append("  builtin print -r -- \"promptsubst=${options[promptsubst]} promptbang=${options[promptbang]} promptpercent=${options[promptpercent]}\" >|\"$__scenetake_dir/$1.opts\" 2>/dev/null\n");
        finish.Append("  builtin emulate -L zsh\n");
        finish.Append("  builtin local __scenetake_k __scenetake_t\n");
        // typeset -p leaves out the value of a variable that hides it (typeset -H), as the colors function makes $fg and
        // $reset_color.
        finish.Append("  { builtin typeset -p; for __scenetake_k in ${(ok)parameters[(R)*hideval*]}; do\n");
        finish.Append("    __scenetake_t=${parameters[$__scenetake_k]}; [[ $__scenetake_t == *(special|readonly)* ]] && builtin continue\n");
        finish.Append("    case $__scenetake_t in\n");
        finish.Append("      association*) builtin print -r -- \"typeset -gAH $__scenetake_k=( ${(@Pkvqqqq)__scenetake_k} )\";;\n");
        finish.Append("      array*) builtin print -r -- \"typeset -gaH $__scenetake_k=( ${(@Pqqqq)__scenetake_k} )\";;\n");
        finish.Append("      *-export*) builtin print -r -- \"export -H $__scenetake_k=${(Pqqqq)__scenetake_k}\";;\n");
        finish.Append("      integer*) builtin print -r -- \"typeset -giH $__scenetake_k=${(Pqqqq)__scenetake_k}\";;\n");
        finish.Append("      float*) builtin print -r -- \"typeset -gFH $__scenetake_k=${(Pqqqq)__scenetake_k}\";;\n");
        finish.Append("      *) builtin print -r -- \"typeset -gH $__scenetake_k=${(Pqqqq)__scenetake_k}\";;\n");
        finish.Append("    esac; done } >|\"$__scenetake_dir/$1.vars\" 2>/dev/null\n");
        // zstyle -L lists the styles, which vcs_info and the prompt themes read their settings from, as commands. A shell
        // that has not used zstyle has none, and does not load its module for this.
        finish.Append("  builtin zmodload -e zsh/zutil && builtin zstyle -L >|\"$__scenetake_dir/$1.styles\" 2>/dev/null\n");
        finish.Append("  { for __scenetake_k in ${(ok)functions}; do builtin print -r -- \"functions[${(q)__scenetake_k}]=${(qqqq)functions[$__scenetake_k]}\"; done } >|\"$__scenetake_dir/$1.funcs\" 2>/dev/null\n");
        finish.Append("  { for __scenetake_k in ${(ok)aliases}; do builtin print -r -- \"aliases[${(q)__scenetake_k}]=${(qqqq)aliases[$__scenetake_k]}\"; done\n");
        finish.Append("    for __scenetake_k in ${(ok)galiases}; do builtin print -r -- \"galiases[${(q)__scenetake_k}]=${(qqqq)galiases[$__scenetake_k]}\"; done\n");
        finish.Append("    for __scenetake_k in ${(ok)saliases}; do builtin print -r -- \"saliases[${(q)__scenetake_k}]=${(qqqq)saliases[$__scenetake_k]}\"; done } >|\"$__scenetake_dir/$1.alias\" 2>/dev/null\n");
        finish.Append("}\n");
        // Without the login files' prompt, as for bash (BashState.BuildScript). zsh stops reading this file at an
        // assignment to a readonly parameter, so a readonly one is left as it is. PS1, PROMPT, and prompt share one
        // value, so clearing PS1 would clear a readonly PROMPT too.
        if (promptColumns is not null)
            finish.Append("{ [[ ${parameters[PS1]-}${parameters[PROMPT]-}${parameters[prompt]-} == *readonly* ]] || PS1=''; [[ ${parameters[precmd_functions]-} == *readonly* ]] || precmd_functions=(); builtin unfunction precmd || :; } 2>/dev/null\n");
        finish.Append("__scenetake_dump base\n");
        if (promptColumns is { } columns)
            finish.Append(DrawPromptFunction(columns));

        finish.Append("{\n").Append(restore).Append(":\n} 2>>\"$__scenetake_dir/restore.err\" || :\n");
        // The prompt is drawn before the dumps, so what precmd changes goes on to the next command, as it does between
        // two commands in a terminal.
        finish.Append("__scenetake_save() { ").Append(promptColumns is null ? "" : "__scenetake_prompt $? || :; ")
            .Append("__scenetake_dump final; builtin print -rn -- \"$PWD\" >|\"$__scenetake_dir/final.pwd\" 2>/dev/null; [[ -d $PWD ]] || : >|\"$__scenetake_dir/final.gone\" 2>/dev/null; }\n");
        // set -x in a step would trace the save into the recording, so the trap drops its stderr. zsh still traces the
        // trap's call itself.
        finish.Append("builtin trap '{ __scenetake_save; } 2>/dev/null' EXIT\n");

        return [(".zshenv", zshenv), (".zprofile", zprofile), (".zlogin", zlogin), ("finish.zsh", finish.ToString())];
    }

    /// <summary>
    /// <c>__scenetake_prompt</c>, which draws the prompt into <c>final.prompt</c> as zsh draws it after a command: the
    /// precmd hooks run with <c>$?</c> as the command left it, then PS1 gets prompt expansion with the scenario's
    /// prompt options (<c>${(%%)PS1}</c>). It draws nothing while PS1 is empty after the hooks.
    /// </summary>
    /// <remarks>
    /// err_exit and nounset are turned off inside, as for bash: either would end the shell before the state is saved.
    /// local_options keeps that to the function. Everything the prompt prints is dropped, because the command's
    /// output is still being recorded. zsh without a terminal sets COLUMNS to 0, which a theme may loop on, so 0 gets
    /// the scenario's width too.
    /// </remarks>
    private static string DrawPromptFunction(int columns) =>
        "__scenetake_status() { return $1 }\n" +
        "__scenetake_prompt() {\n" +
        "  [[ -n ${PS1-}${functions[precmd]-}${precmd_functions[*]-} ]] || return 0\n" +
        "  builtin setopt localoptions noerrexit noerrreturn unset\n" +
        $"  builtin local __scenetake_s=$1 __scenetake_f; builtin local -x COLUMNS=$(( COLUMNS > 0 ? COLUMNS : {columns} ))\n" +
        "  {\n" +
        "    if (( ${+functions[precmd]} )); then __scenetake_status $__scenetake_s; precmd; fi\n" +
        "    for __scenetake_f in \"${precmd_functions[@]}\"; do __scenetake_status $__scenetake_s; \"$__scenetake_f\"; done\n" +
        "    if [[ -n ${PS1-} ]]; then __scenetake_status $__scenetake_s; builtin print -rn -- \"${(%%)PS1}\" >|\"$__scenetake_dir/final.prompt\"; fi\n" +
        "  } </dev/null >/dev/null 2>&1\n" +
        "}\n";
}

/// <summary>
/// Reads the dumps of zsh's <c>typeset -p</c> and of its <c>functions</c>, <c>aliases</c>, <c>galiases</c>, and
/// <c>saliases</c> tables, and writes the statements that make a fresh shell look like the saved one.
/// </summary>
internal static class ZshDump
{
    // Variables that zsh changes by itself, or that belong to the shell rather than to the steps. ZDOTDIR is
    // scenetake's own while zsh starts. The second group are the tables that zsh loads by itself once something reads
    // them (zsh/parameter, zsh/zleparameter, zsh/terminfo, zsh/termcap), as vcs_info and the prompt themes do, and
    // typeset -p then lists them. A fresh shell refuses `typeset -A commands`, and that error stops the restore and the
    // EXIT trap after it. A table that a step loads with zmodload, such as mapfile, prints without a value, and
    // BuildRestore leaves it out.
    private static readonly HashSet<string> SkippedVariables = new(StringComparer.Ordinal)
    {
        "0", "_", "ARGC", "COLUMNS", "EPOCHREALTIME", "EPOCHSECONDS", "ERRNO", "HISTCMD", "LINENO", "LINES", "OPTARG",
        "OPTIND", "PPID", "PWD", "RANDOM", "SECONDS", "SHLVL", "TRY_BLOCK_ERROR", "TRY_BLOCK_INTERRUPT", "TTY",
        "TTYIDLE", "ZDOTDIR", "ZSH_ARGZERO", "ZSH_EVAL_CONTEXT", "ZSH_EXECUTION_STRING", "ZSH_SUBSHELL", "argv",
        "epochtime", "funcfiletrace", "funcsourcetrace", "funcstack", "functrace", "pipestatus", "status",
        "zsh_eval_context",
        "aliases", "builtins", "commands", "dirstack", "dis_aliases", "dis_builtins", "dis_functions",
        "dis_functions_source", "dis_galiases", "dis_patchars", "dis_reswords", "dis_saliases", "functions",
        "functions_source", "galiases", "history", "historywords", "jobdirs", "jobstates", "jobtexts", "keymaps",
        "modules", "nameddirs", "options", "parameters", "patchars", "reswords", "saliases",
        "termcap", "terminfo", "userdirs", "usergroups", "widgets", "zsh_scheduled_events",
    };

    internal static bool IsSkippedVariable(string name) =>
        SkippedVariables.Contains(name) || name.StartsWith("__scenetake", StringComparison.Ordinal);

    /// <summary>
    /// The statements that restore what changed between the base dumps (the shell after its login files) and the
    /// final ones (the shell at exit): the folder, the variables, the prompt options, the functions, the aliases, then
    /// the styles. Exported variables that changed are added to <paramref name="exports"/>.
    /// </summary>
    internal static string BuildRestore(
        string baseVars, string finalVars,
        string baseFunctions, string finalFunctions,
        string baseAliases, string finalAliases,
        string baseOptions, string finalOptions,
        string folder,
        List<KeyValuePair<string, string?>> exports,
        string baseStyles = "", string finalStyles = "")
    {
        var restore = new StringBuilder();
        // -q runs no chpwd hook, which could print.
        restore.Append("builtin cd -q -- ").Append(BashDump.Quote(folder)).Append(" || builtin print -r -- ")
            .Append(BashDump.Quote($"could not return to {folder}: it no longer exists or cannot be entered")).Append(" >&2\n");

        var before = SplitDeclarations(baseVars);
        var after = SplitDeclarations(finalVars);
        foreach (var (name, statement) in after)
        {
            if (IsSkippedVariable(name) || (before.TryGetValue(name, out var old) && (old == statement || IsReadonly(old))))
                continue;
            // A declaration without a value carries none, as a module's table such as mapfile after zmodload zsh/mapfile
            // prints. Restored, that table would keep a later zmodload from loading the module.
            if (!statement.Contains('='))
                continue;
            // Restored with -r, a tied pair stops zsh reading the restore, at once or one step later, so a pair that a step
            // made readonly carries without it.
            restore.Append(statement.Contains('\n') && IsReadonly(statement) ? WithoutReadonly(statement) : statement).Append('\n');
            if (statement.StartsWith("export ", StringComparison.Ordinal) && !statement.Contains('\n'))
                exports.Add(new(name, ShellText.AssignedValue(statement)));
        }

        foreach (var (name, statement) in before)
        {
            if (!after.ContainsKey(name) && !IsSkippedVariable(name) && !IsReadonly(statement))
                restore.Append("builtin unset -v -- ").Append(BashDump.Quote(name)).Append('\n');
        }

        // The options of prompt expansion, as `promptsubst=on promptbang=off ...`: a prompt such as
        // PROMPT='$(git_prompt_info)' needs prompt_subst in every later shell. No other option carries.
        var optionsBefore = SplitOptions(baseOptions);
        foreach (var (name, value) in SplitOptions(finalOptions))
        {
            if (optionsBefore.TryGetValue(name, out var old) && old != value)
                restore.Append(value == "on" ? "builtin setopt " : "builtin unsetopt ").Append(name).Append('\n');
        }

        AppendEntries(restore, SplitEntries(baseFunctions), SplitEntries(finalFunctions));
        AppendEntries(restore, SplitEntries(baseAliases), SplitEntries(finalAliases));
        AppendStyles(restore, SplitStyles(baseStyles), SplitStyles(finalStyles));
        return restore.ToString();
    }

    private static void AppendStyles(StringBuilder restore, Dictionary<string, string> before, Dictionary<string, string> after)
    {
        foreach (var (key, statement) in after)
        {
            if (!before.TryGetValue(key, out var old) || old != statement)
                restore.Append("builtin ").Append(statement).Append('\n');
        }

        foreach (var key in before.Keys)
        {
            if (!after.ContainsKey(key))
                restore.Append("builtin zstyle -d ").Append(key).Append('\n');
        }
    }

    /// <summary>The <c>zstyle</c> commands of a <c>zstyle -L</c> dump, by their pattern and style as they are written.</summary>
    internal static Dictionary<string, string> SplitStyles(string dump)
    {
        var styles = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var statement in ShellText.SplitStatements(dump))
        {
            if (!statement.StartsWith("zstyle ", StringComparison.Ordinal))
                continue;
            // -e: the value is code that zstyle runs for each lookup.
            var start = statement.StartsWith("zstyle -e ", StringComparison.Ordinal) ? 10 : 7;
            var patternEnd = ShellText.WordEnd(statement, start);
            if (patternEnd >= statement.Length)
                continue;
            styles[statement[start..ShellText.WordEnd(statement, patternEnd + 1)]] = statement;
        }

        return styles;
    }

    /// <summary>
    /// Whether a <c>typeset -p</c> statement declares its variable readonly, as <c>typeset -r PROMPT=...</c>. zsh stops
    /// reading the restore at an assignment to, or an unset of, a variable the login files made readonly, so the
    /// restore leaves such a variable out.
    /// </summary>
    internal static bool IsReadonly(string statement)
    {
        // A tied pair is two lines, and the readonly half, PATH or path, may be either.
        foreach (var line in statement.Split('\n'))
        {
            var rest = line.AsSpan(line.StartsWith("export ", StringComparison.Ordinal) ? 7 : line.StartsWith("typeset ", StringComparison.Ordinal) ? 8 : line.Length);
            while (rest.Length > 0 && rest[0] == '-')
            {
                var space = rest.IndexOf(' ');
                var option = space < 0 ? rest : rest[..space];
                if (option.Contains('r'))
                    return true;
                rest = space < 0 ? [] : rest[(space + 1)..];
            }
        }

        return false;
    }

    /// <summary>
    /// <paramref name="statement"/> with the readonly flag taken out of each line's options, as
    /// <c>export -rT PATH path=(...)</c> becomes <c>export -T PATH path=(...)</c>.
    /// </summary>
    internal static string WithoutReadonly(string statement)
    {
        var text = new StringBuilder(statement.Length);
        var first = true;
        foreach (var line in statement.Split('\n'))
        {
            if (!first)
                text.Append('\n');
            first = false;
            var at = line.StartsWith("export ", StringComparison.Ordinal) ? 7 : line.StartsWith("typeset ", StringComparison.Ordinal) ? 8 : line.Length;
            text.Append(line, 0, at);
            while (at < line.Length && line[at] == '-')
            {
                var space = line.IndexOf(' ', at);
                var end = space < 0 ? line.Length : space + 1;
                var option = line.AsSpan(at, end - at);
                // An option of only r goes away, and -arT keeps the rest as -aT.
                if (option.TrimEnd(' ').Length > 2 || !option.Contains('r'))
                {
                    foreach (var c in option)
                    {
                        if (c != 'r')
                            text.Append(c);
                    }
                }

                at = end;
            }

            text.Append(line, at, line.Length - at);
        }

        return text.ToString();
    }

    /// <summary>
    /// The statements of a <c>typeset -p</c> dump by variable name. A tied pair, such as PATH and path, is two
    /// statements under the array's name, kept together.
    /// </summary>
    internal static Dictionary<string, string> SplitDeclarations(string dump)
    {
        var statements = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var statement in ShellText.SplitStatements(dump))
        {
            if (DeclarationName(statement) is not { } name)
                continue;
            // A variable that hides its value is declared without it first.
            statements[name] = statements.TryGetValue(name, out var first) && first.Contains('=') ? first + "\n" + statement : statement;
        }

        return statements;
    }

    /// <summary>
    /// The variable a <c>typeset</c> or <c>export</c> statement sets: <c>typeset -g foo=bar</c> gives foo, and
    /// <c>export -T PATH path=( ... )</c> gives path. Null for another line.
    /// </summary>
    internal static string? DeclarationName(string statement)
    {
        ReadOnlySpan<char> rest;
        if (statement.StartsWith("typeset ", StringComparison.Ordinal))
            rest = statement.AsSpan(8);
        else if (statement.StartsWith("export ", StringComparison.Ordinal))
            rest = statement.AsSpan(7);
        else
            return null;

        // The options, such as -g, -a, -i10, or -aT.
        while (rest.Length > 0 && rest[0] == '-')
        {
            var space = rest.IndexOf(' ');
            if (space < 0)
                return null;
            rest = rest[(space + 1)..];
        }

        var end = rest.IndexOfAny('=', ' ');
        if (end < 0)
            return rest.Length > 0 ? rest.ToString() : null;
        if (rest[end] == '=')
            return end > 0 ? rest[..end].ToString() : null;

        // A tied pair: the scalar's name, then the array's, which takes the value.
        var next = rest[(end + 1)..];
        var equals = next.IndexOfAny('=', ' ');
        return equals > 0 && next[equals] == '=' ? next[..equals].ToString() : rest[..end].ToString();
    }

    /// <summary>The options of a <c>name=on name=off</c> line, by name. Only names of letters pass, so a restore line holds nothing else.</summary>
    internal static Dictionary<string, string> SplitOptions(string dump)
    {
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var word in dump.Split([' ', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries))
        {
            var equals = word.IndexOf('=');
            if (equals > 0 && word[(equals + 1)..] is "on" or "off" && IsLetters(word.AsSpan(0, equals)))
                options[word[..equals]] = word[(equals + 1)..];
        }

        return options;

        static bool IsLetters(ReadOnlySpan<char> name)
        {
            foreach (var c in name)
            {
                if (!char.IsAsciiLetter(c))
                    return false;
            }

            return true;
        }
    }

    /// <summary>The lines of a functions or aliases dump, <c>functions[name]=body</c>, by the part before <c>=</c>.</summary>
    internal static Dictionary<string, string> SplitEntries(string dump)
    {
        var entries = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var raw in dump.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            var open = line.IndexOf('[');
            var close = line.IndexOf("]=", StringComparison.Ordinal);
            if (open > 0 && close > open)
                entries[line[..(close + 1)]] = line;
        }

        return entries;
    }

    private static void AppendEntries(StringBuilder restore, Dictionary<string, string> before, Dictionary<string, string> after)
    {
        foreach (var (key, line) in after)
        {
            if (!IsOwnEntry(key) && (!before.TryGetValue(key, out var old) || old != line))
                restore.Append(line).Append('\n');
        }

        foreach (var key in before.Keys)
        {
            if (!after.ContainsKey(key) && !IsOwnEntry(key) && RemoveEntry(key) is { } remove)
                restore.Append(remove).Append('\n');
        }
    }

    private static bool IsOwnEntry(string key) => key.StartsWith("functions[__scenetake", StringComparison.Ordinal);

    // The name is quoted as the dump quoted it, which unfunction and unalias read as zsh does.
    private static string? RemoveEntry(string key)
    {
        var open = key.IndexOf('[');
        var name = key[(open + 1)..^1];
        return key[..open] switch
        {
            "functions" => "builtin unfunction -- " + name,
            "aliases" or "galiases" => "builtin unalias -- " + name,
            "saliases" => "builtin unalias -s -- " + name,
            _ => null,
        };
    }
}

/// <summary>
/// The sh family (dash, ash, ksh, mksh, and bash started as sh): a shell that runs a command reads no startup file
/// after its login files, so the restore goes on the command's first line, as for PowerShell, and the line numbers
/// stay. It carries the folder and the variables only: dash and ash cannot list their functions, and an alias that
/// the first line defines is not used on that line.
/// </summary>
internal sealed class PosixShellState() : ShellState(promptColumns: null)
{
    // The restore statements for the next command, cumulative since pre's first command.
    private string _restore = "";

    internal override bool CarriesFunctionsAndAliases => false;

    protected override PreparedCommand Prepare(string command, string folder)
    {
        var script = Path.Combine(folder, "restore.sh");
        File.WriteAllText(script, BuildScript(ScriptPath(folder), _restore, CallerPath), new UTF8Encoding(false));
        return new PreparedCommand(". " + BashDump.Quote(ScriptPath(script)) + "; " + command, null);
    }

    protected override void Take(string folder, List<KeyValuePair<string, string?>> exports)
    {
        string Read(string name) => File.ReadAllText(Path.Combine(folder, name));
        // No final.pwd: the EXIT trap did not run (exec, or the command's own EXIT trap). The state stays as it was.
        if (!File.Exists(Path.Combine(folder, "final.pwd")) || !File.Exists(Path.Combine(folder, "base.vars")))
            return;

        Folder = Read("final.pwd");
        FolderExists = !File.Exists(Path.Combine(folder, "final.gone"));
        _restore = PosixShellDump.BuildRestore(
            Read("base.vars"), Read("final.vars"),
            Read("base.exports"), Read("final.exports"),
            Folder,
            exports);
    }

    /// <summary>The script the command's first line reads. Every line keeps quiet: what the shell prints here would be recorded.</summary>
    internal static string BuildScript(string folder, string restore, string? callerPath = null)
    {
        // dash has no `builtin`. `command` passes over a function named cd or printf, and special built-ins, such as
        // set, export, unset, and trap, come before functions anyway.
        var script = new StringBuilder();
        script.Append("# Written by scenetake: the state of the commands before this one (ShellState.cs).\n");
        script.Append("__scenetake_dir=").Append(BashDump.Quote(folder)).Append('\n');
        script.Append(ShellText.KeepPath(callerPath));
        script.Append("__scenetake_dump() { { set >|\"$__scenetake_dir/$1.vars\"; export -p >|\"$__scenetake_dir/$1.exports\"; } 2>/dev/null; }\n");
        script.Append("__scenetake_dump base\n");
        script.Append("{\n").Append(restore).Append(":\n} 2>>\"$__scenetake_dir/restore.err\" || :\n");
        script.Append("__scenetake_save() { __scenetake_dump final; command printf '%s' \"$PWD\" >|\"$__scenetake_dir/final.pwd\" 2>/dev/null; [ -d \"$PWD\" ] || : >|\"$__scenetake_dir/final.gone\" 2>/dev/null; }\n");
        script.Append("trap __scenetake_save EXIT\n");
        return script.ToString();
    }
}

/// <summary>Reads the dumps of <c>set</c> and <c>export -p</c>, and writes the statements that make a fresh shell look like the saved one.</summary>
internal static class PosixShellDump
{
    /// <summary>
    /// The statements that restore what changed between the base dumps (the shell after its login files) and the
    /// final ones (the shell at exit): the folder, the variables, then what is exported. Exported variables that
    /// changed are added to <paramref name="exports"/>.
    /// </summary>
    internal static string BuildRestore(
        string baseVars, string finalVars,
        string baseExports, string finalExports,
        string folder,
        List<KeyValuePair<string, string?>> exports)
    {
        var restore = new StringBuilder();
        restore.Append("command cd -- ").Append(BashDump.Quote(folder)).Append(" || command printf '%s\\n' ")
            .Append(BashDump.Quote($"could not return to {folder}: it no longer exists or cannot be entered")).Append(" >&2\n");

        // Each shell writes its values in quotes that it reads back, so a statement is restored as written.
        var before = SplitAssignments(baseVars);
        var after = SplitAssignments(finalVars);
        foreach (var (name, statement) in after)
        {
            if (!BashDump.IsSkippedVariable(name) && !(before.TryGetValue(name, out var old) && old == statement))
                restore.Append(statement).Append('\n');
        }

        foreach (var name in before.Keys)
        {
            if (!after.ContainsKey(name) && !BashDump.IsSkippedVariable(name))
                restore.Append("unset -v ").Append(name).Append('\n');
        }

        var exportedBefore = SplitExports(baseExports);
        foreach (var (name, statement) in SplitExports(finalExports))
        {
            if (BashDump.IsSkippedVariable(name) || (exportedBefore.TryGetValue(name, out var old) && old == statement))
                continue;
            restore.Append("export ").Append(name).Append('\n');
            exports.Add(new(name, ShellText.AssignedValue(statement) ?? (after.TryGetValue(name, out var assignment) ? ShellText.AssignedValue(assignment) : null)));
        }

        return restore.ToString();
    }

    /// <summary>The <c>name=value</c> statements of a <c>set</c> dump by name. Other lines, such as a function bash lists, are left out.</summary>
    internal static Dictionary<string, string> SplitAssignments(string dump)
    {
        var statements = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var statement in ShellText.SplitStatements(dump))
        {
            var equals = statement.IndexOf('=');
            if (equals > 0 && ShellText.IsName(statement.AsSpan(0, equals)))
                statements[statement[..equals]] = statement;
        }

        return statements;
    }

    /// <summary>The statements of an <c>export -p</c> dump by name: <c>export NAME='value'</c>, or <c>export NAME</c> without a value.</summary>
    internal static Dictionary<string, string> SplitExports(string dump)
    {
        var statements = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var statement in ShellText.SplitStatements(dump))
        {
            if (!statement.StartsWith("export ", StringComparison.Ordinal))
                continue;

            var rest = statement.AsSpan(7);
            while (rest.Length > 0 && rest[0] == '-')
            {
                var space = rest.IndexOf(' ');
                rest = space < 0 ? [] : rest[(space + 1)..];
            }

            var end = rest.IndexOfAny('=', ' ');
            var name = end < 0 ? rest : rest[..end];
            if (ShellText.IsName(name))
                statements[name.ToString()] = statement;
        }

        return statements;
    }
}

/// <summary>
/// PowerShell: the command runs as a script block of its own, after the restore and before the save, so its errors
/// show its own lines and no path of scenetake's. Windows PowerShell's Write-Error still shows the line of run.ps1
/// that called the block. Nothing catches around it: a <c>try</c> or a <c>trap</c> anywhere above the command makes
/// an error that stops one statement, such as <c>1/0</c>, stop the whole command. So a command that ends with a
/// terminating error, <c>exit</c>, or a <c>break</c> or <c>continue</c> outside a loop saves nothing, and the next one
/// gets the state of the commands before it. The state goes from one command to the next as a CliXml file, which
/// PowerShell reads and writes itself.
/// </summary>
internal sealed class PowerShellState(int? promptColumns) : ShellState(promptColumns)
{
    // The state the last command saved, or null before the first one.
    private string? _input;

    // Runs command.ps1 between restore.ps1 and save.ps1 of the folder in $__scenetake_dir. A command that does not
    // parse runs nothing, as when it runs alone, and its error names its own lines. The command's block is called on
    // the first line, because pwsh shows where an error is when it comes from below the first line, and Write-Error
    // places its error at that call. $? is read after the command's last line, as -Command reads it for the exit code.
    // A script of named blocks (begin, process, end) takes no statement after them, so there $? is read at the end of
    // the block that runs last, clean or else end, or in an end block of its own. A command that returns early leaves $__scenetake_ok unset and exits
    // 0, as -Command does.
    private const string RunScript =
        """
        $__scenetake_text = [IO.File]::ReadAllText($__scenetake_dir + '/command.ps1'); $__scenetake_tokens = $__scenetake_errors = $null; $__scenetake_ast = [System.Management.Automation.Language.Parser]::ParseInput($__scenetake_text, [ref]$__scenetake_tokens, [ref]$__scenetake_errors); if ($__scenetake_errors.Count) { throw [System.Management.Automation.ParseException]::new($__scenetake_errors) }; $__scenetake_run = $__scenetake_text + "`n`$__scenetake_ok = `$?"; if ($__scenetake_ast.BeginBlock -or $__scenetake_ast.ProcessBlock -or $__scenetake_ast.DynamicParamBlock -or $__scenetake_ast.CleanBlock -or ($__scenetake_ast.EndBlock -and -not $__scenetake_ast.EndBlock.Unnamed)) { $__scenetake_last = $(if ($__scenetake_ast.CleanBlock) { $__scenetake_ast.CleanBlock } else { $__scenetake_ast.EndBlock }); $__scenetake_run = $(if ($__scenetake_last) { $__scenetake_text.Insert($__scenetake_last.Extent.EndOffset - 1, "`n`$__scenetake_ok = `$?`n") } else { $__scenetake_text + "`nend { `$__scenetake_ok = `$? }" }) }; . ([scriptblock]::Create([IO.File]::ReadAllText($__scenetake_dir + '/restore.ps1'))); $__scenetake_ok = $null; . ([scriptblock]::Create($__scenetake_run))
        . ([scriptblock]::Create([IO.File]::ReadAllText($__scenetake_dir + '/save.ps1'))); if ($__scenetake_ok -eq $false) { exit 1 }
        """;

    protected override PreparedCommand Prepare(string command, string folder)
    {
        var utf8 = new UTF8Encoding(false);
        File.WriteAllText(Path.Combine(folder, "restore.ps1"), BuildRestore(_input, Path.Combine(folder, "restore.err")), utf8);
        // The prompt is drawn before the save, so what the prompt function changes goes on to the next command, as it
        // does between two commands in a terminal.
        var save = BuildSave(Path.Combine(folder, "state.xml"), Path.Combine(folder, "exports.txt"), Path.Combine(folder, "restore.err"), Path.Combine(folder, "final.pwd"));
        if (DrawsPrompt)
            save = BuildDrawPrompt(Path.Combine(folder, "final.prompt"), Path.Combine(folder, "prompt.err")) + "\n" + save;
        File.WriteAllText(Path.Combine(folder, "save.ps1"), save, utf8);
        File.WriteAllText(Path.Combine(folder, "command.ps1"), command, utf8);
        File.WriteAllText(Path.Combine(folder, "run.ps1"), RunScript, utf8);
        // The scripts are read as text and run as script blocks: Windows PowerShell's default execution policy
        // refuses to run a .ps1 file, and a script block is not checked. run.ps1 names no folder, because Windows
        // PowerShell shows its line with an error from Write-Error.
        return new PreparedCommand($"$__scenetake_dir = {Literal(folder)}; . ([scriptblock]::Create([IO.File]::ReadAllText($__scenetake_dir + '/run.ps1')))", null);
    }

    protected override void Take(string folder, List<KeyValuePair<string, string?>> exports)
    {
        var state = Path.Combine(folder, "state.xml");
        if (!File.Exists(state))
            return;

        // The folder is removed after this, so the state moves to a file of its own.
        var kept = Path.Combine(Path.GetDirectoryName(folder)!, "powershell-state.xml");
        File.Copy(state, kept, overwrite: true);
        _input = kept;
        var location = Path.Combine(folder, "final.pwd");
        if (File.Exists(location))
            Folder = File.ReadAllText(location);
        Prompt = ReadPrompt(folder);

        var exportsPath = Path.Combine(folder, "exports.txt");
        if (!File.Exists(exportsPath))
            return;

        foreach (var line in File.ReadAllLines(exportsPath))
        {
            var space = line.IndexOf(' ');
            if (space <= 0)
                continue;
            try
            {
                exports.Add(new(
                    Encoding.UTF8.GetString(Convert.FromBase64String(line[..space])),
                    Encoding.UTF8.GetString(Convert.FromBase64String(line[(space + 1)..]))));
            }
            catch (FormatException)
            {
                // A line the save cut short.
            }
        }
    }

    /// <summary>A single-quoted PowerShell string.</summary>
    internal static string Literal(string text) => "'" + text.Replace("'", "''") + "'";

    // Variables that PowerShell sets by itself as commands run. The others that it starts with are in the noted
    // shell, so only the preference variables among them pass on, when a step changes them.
    private const string SkippedVariables = "'LASTEXITCODE','Matches','StackTrace','_','PSItem','PWD','args','input','MyInvocation','PSBoundParameters','PSCmdlet','PSCommandPath','PSScriptRoot','this','foreach','switch','sender','EventArgs','Event','EventSubscriber','SourceArgs','SourceEventArgs'";

    // Only Windows has one environment variable for names that differ in case. On Linux and macOS, sct_case and SCT_CASE
    // are two, and @{}, which matches keys in any case, would keep one of them.
    private static readonly string EnvironmentTable = OperatingSystem.IsWindows() ? "@{}" : "[System.Collections.Hashtable]::new([System.StringComparer]::Ordinal)";

    internal static string BuildRestore(string? input, string errors) =>
        $$"""
        # Written by scenetake: notes the shell as it started, then restores the state of the commands before this one (ShellState.cs).
        $global:__scenetake_base = @{ Variables = @{}; Functions = @{}; Aliases = @{}; Environment = {{EnvironmentTable}} }
        foreach ($__scenetake_item in Get-Variable -Scope Global) { $global:__scenetake_base.Variables[$__scenetake_item.Name] = $(if ($__scenetake_item.Name -like '*Preference') { "$($__scenetake_item.Value)" } else { $null }) }
        foreach ($__scenetake_item in Get-ChildItem function:) { $global:__scenetake_base.Functions[$__scenetake_item.Name] = $__scenetake_item.Definition }
        foreach ($__scenetake_item in Get-Alias) { $global:__scenetake_base.Aliases[$__scenetake_item.Name] = $__scenetake_item.Definition }
        foreach ($__scenetake_item in Get-ChildItem env:) { $global:__scenetake_base.Environment[$__scenetake_item.Name] = $__scenetake_item.Value }
        Remove-Variable -Name __scenetake_item -ErrorAction SilentlyContinue
        {{(input is null ? "" : RestoreFrom(input, errors))}}
        """;

    private static string RestoreFrom(string input, string errors) =>
        $$"""
        try {
            $__scenetake_state = Import-Clixml -LiteralPath {{Literal(input)}}
            try { Set-Location -LiteralPath $__scenetake_state.Location -ErrorAction Stop } catch { [IO.File]::AppendAllText({{Literal(errors)}}, "could not return to $($__scenetake_state.Location): it no longer exists or cannot be entered`n") }
            foreach ($__scenetake_name in $__scenetake_state.Environment.Keys) { [Environment]::SetEnvironmentVariable($__scenetake_name, $__scenetake_state.Environment[$__scenetake_name]) }
            foreach ($__scenetake_name in $__scenetake_state.RemovedEnvironment) { [Environment]::SetEnvironmentVariable($__scenetake_name, [NullString]::Value) }
            foreach ($__scenetake_name in $__scenetake_state.Variables.Keys) { Set-Variable -Scope Global -Name $__scenetake_name -Value $__scenetake_state.Variables[$__scenetake_name] -Force -ErrorAction SilentlyContinue }
            foreach ($__scenetake_name in $__scenetake_state.Functions.Keys) { Set-Item -LiteralPath "function:global:$__scenetake_name" -Value ([scriptblock]::Create($__scenetake_state.Functions[$__scenetake_name])) -ErrorAction SilentlyContinue }
            foreach ($__scenetake_name in $__scenetake_state.Aliases.Keys) { Set-Alias -Scope Global -Name $__scenetake_name -Value $__scenetake_state.Aliases[$__scenetake_name] -Force -ErrorAction SilentlyContinue }
        } catch {
            [IO.File]::AppendAllText({{Literal(errors)}}, "could not restore the shell state: $($_.Exception.Message)`n")
        }
        Remove-Variable -Name __scenetake_state, __scenetake_name -ErrorAction SilentlyContinue
        """;

    /// <summary>
    /// Draws the prompt into <paramref name="output"/> as the host draws it after a command: what <c>Write-Host</c>
    /// writes, with the colors it was given as SGR codes, then the function's first output, or <c>PS&gt;</c> without one. It draws
    /// nothing while the prompt function is the one the shell started with. <c>$?</c> is false in the function when
    /// the command failed, as the host leaves it.
    /// </summary>
    /// <remarks>
    /// The try keeps a failing prompt from ending the shell before the save. It also stops the prompt at an error that
    /// would stop one statement: the warning in <paramref name="errors"/> names it. The streams the host shows besides
    /// output and Write-Host are dropped, since the command's output is still being recorded.
    /// </remarks>
    internal static string BuildDrawPrompt(string output, string errors) =>
        $$"""
        # Written by scenetake: draws the prompt as the host draws it after a command (ShellState.cs).
        $__scenetake_prompt = Get-Item -LiteralPath function:prompt -ErrorAction Ignore
        if ($null -ne $__scenetake_prompt -and $__scenetake_prompt.Definition -cne $global:__scenetake_base.Functions['prompt']) {
            try {
                if ($__scenetake_ok -eq $false) { Write-Error -Message 'failed' -ErrorAction Ignore }
                $__scenetake_items = @(prompt 2>$null 3>$null 4>$null 5>$null 6>&1)
                $__scenetake_sgr = 30, 34, 32, 36, 31, 35, 33, 37, 90, 94, 92, 96, 91, 95, 93, 97
                # Write-Host gives each message the console's colors unless it is given its own, and those draw as the
                # terminal's default.
                $__scenetake_fg = $__scenetake_bg = -1
                try { $__scenetake_fg = [int]$Host.UI.RawUI.ForegroundColor; $__scenetake_bg = [int]$Host.UI.RawUI.BackgroundColor } catch { }
                $__scenetake_drawn = [Text.StringBuilder]::new()
                $__scenetake_returned = $null
                foreach ($__scenetake_item in $__scenetake_items) {
                    if ($__scenetake_item -is [System.Management.Automation.InformationRecord]) {
                        $__scenetake_message = $__scenetake_item.MessageData
                        if ($__scenetake_message -isnot [System.Management.Automation.HostInformationMessage]) { continue }
                        $__scenetake_style = ''
                        $__scenetake_color = $(if ($null -eq $__scenetake_message.ForegroundColor) { -1 } else { [int]$__scenetake_message.ForegroundColor })
                        if ($__scenetake_color -ge 0 -and $__scenetake_color -le 15 -and $__scenetake_color -ne $__scenetake_fg) { $__scenetake_style += "$([char]27)[$($__scenetake_sgr[$__scenetake_color])m" }
                        $__scenetake_color = $(if ($null -eq $__scenetake_message.BackgroundColor) { -1 } else { [int]$__scenetake_message.BackgroundColor })
                        if ($__scenetake_color -ge 0 -and $__scenetake_color -le 15 -and $__scenetake_color -ne $__scenetake_bg) { $__scenetake_style += "$([char]27)[$($__scenetake_sgr[$__scenetake_color] + 10)m" }
                        $null = $__scenetake_drawn.Append($__scenetake_style).Append([string]$__scenetake_message.Message)
                        if ($__scenetake_style) { $null = $__scenetake_drawn.Append("$([char]27)[0m") }
                        if (-not $__scenetake_message.NoNewLine) { $null = $__scenetake_drawn.Append("`n") }
                    } elseif ($null -eq $__scenetake_returned) {
                        $__scenetake_returned = $(if ($null -eq $__scenetake_item) { '' } else { $__scenetake_item.ToString() })
                    }
                }
                if ([string]::IsNullOrEmpty($__scenetake_returned)) { $__scenetake_returned = 'PS>' }
                [IO.File]::WriteAllText({{Literal(output)}}, $__scenetake_drawn.ToString() + $__scenetake_returned)
            } catch {
                [IO.File]::AppendAllText({{Literal(errors)}}, "the prompt function failed, and the steps show settings.prompt: $($_.Exception.Message)`n")
            }
        }
        """;

    internal static string BuildSave(string output, string exports, string errors, string location) =>
        $$"""
        # Written by scenetake: saves what this command changed in the shell, for the next command (ShellState.cs).
        try {
            $__scenetake_base = $global:__scenetake_base
            $__scenetake_state = @{ Location = (Get-Location).Path; Environment = {{EnvironmentTable}}; RemovedEnvironment = @(); Variables = @{}; Functions = @{}; Aliases = @{} }
            foreach ($__scenetake_item in Get-ChildItem env:) {
                if (-not $__scenetake_base.Environment.ContainsKey($__scenetake_item.Name) -or $__scenetake_base.Environment[$__scenetake_item.Name] -cne $__scenetake_item.Value) { $__scenetake_state.Environment[$__scenetake_item.Name] = $__scenetake_item.Value }
            }
            foreach ($__scenetake_name in $__scenetake_base.Environment.Keys) {
                if ($null -eq [Environment]::GetEnvironmentVariable($__scenetake_name)) { $__scenetake_state.RemovedEnvironment += $__scenetake_name }
            }
            $__scenetake_skip = @({{SkippedVariables}})
            foreach ($__scenetake_item in Get-Variable -Scope Global) {
                $__scenetake_name = $__scenetake_item.Name
                if ($__scenetake_name -like '__scenetake*' -or $__scenetake_skip -contains $__scenetake_name) { continue }
                if ($__scenetake_item.Options -band [System.Management.Automation.ScopedItemOptions]::Constant) { continue }
                if ($__scenetake_base.Variables.ContainsKey($__scenetake_name)) {
                    if ($__scenetake_name -notlike '*Preference' -or $__scenetake_base.Variables[$__scenetake_name] -ceq "$($__scenetake_item.Value)") { continue }
                }
                $__scenetake_state.Variables[$__scenetake_name] = $__scenetake_item.Value
            }
            foreach ($__scenetake_item in Get-ChildItem function:) {
                if (-not $__scenetake_base.Functions.ContainsKey($__scenetake_item.Name) -or $__scenetake_base.Functions[$__scenetake_item.Name] -cne $__scenetake_item.Definition) { $__scenetake_state.Functions[$__scenetake_item.Name] = $__scenetake_item.Definition }
            }
            foreach ($__scenetake_item in Get-Alias) {
                if (-not $__scenetake_base.Aliases.ContainsKey($__scenetake_item.Name) -or $__scenetake_base.Aliases[$__scenetake_item.Name] -cne $__scenetake_item.Definition) { $__scenetake_state.Aliases[$__scenetake_item.Name] = $__scenetake_item.Definition }
            }
            try {
                $__scenetake_state | Export-Clixml -LiteralPath {{Literal(output)}} -Depth 4
            } catch {
                # A variable whose value cannot be written, such as a live connection: the rest still passes on.
                [IO.File]::AppendAllText({{Literal(errors)}}, "could not pass on the variables of this step: $($_.Exception.Message)`n")
                $__scenetake_state.Variables = @{}
                $__scenetake_state | Export-Clixml -LiteralPath {{Literal(output)}} -Depth 4
            }
            $__scenetake_lines = foreach ($__scenetake_name in $__scenetake_state.Environment.Keys) {
                [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($__scenetake_name)) + ' ' + [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes([string]$__scenetake_state.Environment[$__scenetake_name]))
            }
            [IO.File]::WriteAllLines({{Literal(exports)}}, [string[]]@($__scenetake_lines))
            # The folder, as text for the prompt's {dir}: the CLI reads no CliXml.
            [IO.File]::WriteAllText({{Literal(location)}}, [string]$__scenetake_state.Location)
        } catch {
            [IO.File]::AppendAllText({{Literal(errors)}}, "could not save the shell state: $($_.Exception.Message)`n")
        }
        """;
}
