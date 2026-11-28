namespace Loupedeck.MacShortcutsPlugin;

using System.ComponentModel;
using System.Diagnostics;

public sealed class RunShortcutCommand : ActionEditorCommand
{
    private const string ShortcutField = "Shortcut";
    private static readonly TimeSpan PulseDuration = TimeSpan.FromMilliseconds(450);
    private readonly Dictionary<ulong, object> activePulses = new();

    public RunShortcutCommand()
    {
        this.Name = "RunShortcut";
        this.DisplayName = "Run Shortcut";
        this.GroupName = "Shortcuts";
        this.Description = "Run a shortcut from the macOS Shortcuts app.";
        this.ActionEditor.AddControlEx(
            new ActionEditorListbox(ShortcutField, "Shortcut").SetRequired());
        this.ActionEditor.ListboxItemsRequested += this.OnListboxItemsRequested;
    }

    protected override BitmapImage GetCommandImage(ActionEditorActionParameters parameters, int imageWidth, int imageHeight)
    {
        bool isPressed;
        lock (this.activePulses)
        {
            isPressed = parameters is not null && this.activePulses.ContainsKey(parameters.GetHashCode64());
        }

        var filename = isPressed ? "Pressed.png" : "Idle.png";
        return BitmapImage.FromResource(typeof(RunShortcutCommand).Assembly, $"MacShortcutsPlugin.Images.{filename}");
    }

    protected override bool OnUnload()
    {
        lock (this.activePulses)
        {
            this.activePulses.Clear();
        }

        return base.OnUnload();
    }

    private async Task ShowPressAsync(ulong assignment)
    {
        var pulse = new object();
        lock (this.activePulses)
        {
            this.activePulses[assignment] = pulse;
        }

        this.RefreshPressImage();
        await Task.Delay(PulseDuration).ConfigureAwait(false);

        lock (this.activePulses)
        {
            // A newer press keeps the image active for its own full pulse.
            if (!this.activePulses.TryGetValue(assignment, out var current) || !ReferenceEquals(current, pulse))
            {
                return;
            }

            this.activePulses.Remove(assignment);
        }

        this.RefreshPressImage();
    }

    private void RefreshPressImage()
    {
        try
        {
            this.ActionImageChanged();
        }
        catch (InvalidOperationException exception)
        {
            this.Plugin.Log.Warning($"Could not refresh the shortcut key image ({exception.GetType().Name}).");
        }
    }

    private void OnListboxItemsRequested(object? sender, ActionEditorListboxItemsRequestedEventArgs e)
    {
        if (!string.Equals(e.ControlName, ShortcutField, StringComparison.OrdinalIgnoreCase) || !OperatingSystem.IsMacOS())
        {
            return;
        }

        var current = e.ActionEditorState.GetControlValue(e.ControlName);
        var foundCurrent = false;
        var shortcuts = this.ReadShortcutsAsync().GetAwaiter().GetResult();
        this.Plugin.Log.Info($"Shortcut picker found {shortcuts.Length} shortcuts.");
        foreach (var shortcut in shortcuts)
        {
            e.AddItem(shortcut.Id, shortcut.Name, string.Empty);
            foundCurrent |= string.Equals(shortcut.Id, current, StringComparison.OrdinalIgnoreCase);
        }

        if (!foundCurrent && !string.IsNullOrWhiteSpace(current))
        {
            // An existing assignment may store a name from the original text field.
            var label = Guid.TryParse(current, out _) ? "Previously selected shortcut" : current;
            e.AddItem(current, label, string.Empty);
        }
    }

    private async Task<(string Id, string Name)[]> ReadShortcutsAsync()
    {
        var startInfo = new ProcessStartInfo("/usr/bin/shortcuts")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        startInfo.ArgumentList.Add("list");
        startInfo.ArgumentList.Add("--show-identifiers");

        try
        {
            using var process = Process.Start(startInfo);
            if (process is null)
            {
                return [];
            }

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            try
            {
                var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
                var error = process.StandardError.BaseStream.CopyToAsync(Stream.Null, timeout.Token);
                await Task.WhenAll(process.WaitForExitAsync(timeout.Token), output, error).ConfigureAwait(false);
                if (process.ExitCode == 0)
                {
                    return ParseShortcutList(output.Result);
                }

                this.Plugin.Log.Warning($"Could not list macOS shortcuts (exit {process.ExitCode}).");
            }
            catch (OperationCanceledException)
            {
                if (!process.HasExited)
                {
                    process.Kill();
                }

                this.Plugin.Log.Warning("Timed out listing macOS shortcuts.");
            }
        }
        catch (Exception exception) when (exception is Win32Exception or IOException or InvalidOperationException)
        {
            this.Plugin.Log.Error($"Could not list macOS shortcuts ({exception.GetType().Name}).");
        }

        return [];
    }

    internal static (string Id, string Name)[] ParseShortcutList(string output)
    {
        using var reader = new StringReader(output);
        var shortcuts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        while (reader.ReadLine() is { } line)
        {
            var separator = line.LastIndexOf(" (", StringComparison.Ordinal);
            if (separator > 0 && line.EndsWith(')') &&
                Guid.TryParseExact(line.AsSpan(separator + 2, line.Length - separator - 3), "D", out _))
            {
                shortcuts.TryAdd(line[(separator + 2)..^1], line[..separator]);
            }
        }

        return shortcuts.OrderBy(item => item.Value, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(item => item.Key, StringComparer.Ordinal)
            .Select(item => (item.Key, item.Value))
            .ToArray();
    }

    protected override bool RunCommand(ActionEditorActionParameters parameters)
    {
        if (!OperatingSystem.IsMacOS() ||
            !parameters.TryGetString(ShortcutField, out var shortcut) ||
            string.IsNullOrWhiteSpace(shortcut))
        {
            return false;
        }

        var startInfo = new ProcessStartInfo("/usr/bin/shortcuts")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        startInfo.ArgumentList.Add("run");
        startInfo.ArgumentList.Add("--");
        // Older picker versions saved lowercase UUIDs. Shortcuts expects uppercase identifiers.
        startInfo.ArgumentList.Add(Guid.TryParseExact(shortcut, "D", out var id)
            ? id.ToString("D").ToUpperInvariant()
            : shortcut);

        try
        {
            var process = Process.Start(startInfo);
            if (process is null)
            {
                this.Plugin.Log.Error("Could not start macOS Shortcuts.");
                return false;
            }

            _ = this.ObserveRunAsync(process);
            _ = this.ShowPressAsync(parameters.GetHashCode64());
            return true;
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException or ArgumentException)
        {
            this.Plugin.Log.Error($"Could not start macOS Shortcuts ({exception.GetType().Name}).");
            return false;
        }
    }

    private async Task ObserveRunAsync(Process process)
    {
        using (process)
        {
            try
            {
                var output = process.StandardOutput.BaseStream.CopyToAsync(Stream.Null);
                var error = process.StandardError.BaseStream.CopyToAsync(Stream.Null);
                await Task.WhenAll(process.WaitForExitAsync(), output, error).ConfigureAwait(false);
                if (process.ExitCode != 0)
                {
                    this.Plugin.Log.Error($"macOS Shortcuts exited with code {process.ExitCode}.");
                }
            }
            catch (Exception exception) when (exception is IOException or InvalidOperationException)
            {
                this.Plugin.Log.Error($"Could not read the result from macOS Shortcuts ({exception.GetType().Name}).");
            }
        }
    }
}
