using System.Runtime.InteropServices;
using Windows.ApplicationModel.DataTransfer;

namespace Aviary;

/// <summary>
/// The "prove you are not a robot" trick: a page puts a hidden command on the clipboard and asks the person to
/// paste it into Windows. No browser rule stops it, because the person does the pasting. So when text arrives on
/// the clipboard from a page in Aviary, it is looked at once, here, and a disguised command is taken off again.
///
/// <para>Only what Aviary's own web engine put there is read: anything copied in another program, a password
/// manager included, is never looked at. The text is not kept, written down or sent.</para>
/// </summary>
internal static class CopiedCommands
{
    private static bool _watching;

    /// <summary>
    /// enclave-test.ps1: a harmless phrase to treat as a disguised command. A real one on this computer's clipboard would
    /// set off the antivirus. Read only with a scratch profile.
    /// </summary>
    private static readonly string? TestPhrase = AppPaths.IsScratchProfile ? Environment.GetEnvironmentVariable("AVIARY_TEST_ENCLAVE_COPY") : null;

    /// <summary>Tells the person, and asks whether to put it back. Set by the window. True = put it back.</summary>
    public static Func<Enclave.Stop, Task<bool>>? Ask { get; set; }

    /// <summary>On the UI thread, once.</summary>
    public static void Start()
    {
        if (_watching)
        {
            return;
        }

        _watching = true;
        Clipboard.ContentChanged += async (_, _) => await LookAsync();
    }

    private static async Task LookAsync()
    {
        try
        {
            if (!Enclave.On || !AppSettings.GetBool(Enclave.CopiesKey) || !await FromAPageAsync())
            {
                return;
            }

            DataPackageView content = Clipboard.GetContent();
            if (!content.Contains(StandardDataFormats.Text))
            {
                return;
            }

            string text = await content.GetTextAsync();
            Enclave.Stop? found = text.Length > 0 && text == TestPhrase
                ? new Enclave.Stop(string.Empty, "A test phrase was copied.", Enclave.Name, "paste")
                : Enclave.CheckCopied(text);
            if (found is not { } stop)
            {
                return;
            }

            Clipboard.Clear();
            Enclave.Count("copy");
            if (Ask is { } ask && await ask(stop))
            {
                // Now it comes from Aviary itself and not from a page, so it is not looked at again.
                DataPackage back = new();
                back.SetText(text);
                Clipboard.SetContent(back);
                Clipboard.Flush();
            }
        }
        catch (Exception ex)
        {
            // Another program can hold the clipboard shut for a moment. The next copy is looked at as usual.
            Diagnostics.Swallowed(ex, "enclave: look at copied text");
        }
    }

    /// <summary>The program that filled the clipboard is this Aviary's own web engine.</summary>
    private static async Task<bool> FromAPageAsync()
    {
        if (WebViewEnvironment.BrowserProcessId == 0)
        {
            return false;   // no page yet
        }

        IntPtr owner = GetClipboardOwner();
        if (owner == IntPtr.Zero || GetWindowThreadProcessId(owner, out uint pid) == 0 || pid == 0)
        {
            return false;
        }

        if (pid == (uint)WebViewEnvironment.BrowserProcessId)
        {
            return true;
        }

        // After a crash the engine runs again under another number.
        Microsoft.Web.WebView2.Core.CoreWebView2Environment environment = await WebViewEnvironment.GetAsync();
        return environment.GetProcessInfos().Any(p => p.ProcessId == pid);
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetClipboardOwner();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
}
