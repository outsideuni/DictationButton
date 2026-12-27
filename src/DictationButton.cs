using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

/// <summary>The floating button: a click starts and ends the dictation, dragging moves it, a right-click shows the menu.</summary>
internal sealed class DictationButton : Form
{
    private const int MinSamples = Microphone.Rate * 4 / 10;
    /// <summary>The button stays on until you click it. Only if it was forgotten, it turns itself off after this time without a word.</summary>
    private static readonly TimeSpan MaxSilence = TimeSpan.FromMinutes(60);
    /// <summary>After this many passes without a text field, the button says that the words are waiting.</summary>
    private const int PatientPasses = 10;
    /// <summary>Shortest time between two passes of the live recognition in milliseconds.</summary>
    private const int LiveInterval = 200;
    private const string NothingHeard = "I didn't catch anything. Is the right microphone selected?";

    private readonly int diameter;
    private readonly int shadow;
    private readonly Settings settings = new Settings();
    private readonly Recognizer recognizer = new Recognizer();
    private readonly ToolTip hint = new ToolTip { ShowAlways = true };
    private readonly Timer timer = new Timer { Interval = 60 };

    private ButtonState state = ButtonState.Ready;
    private Microphone microphone;
    private TaskCompletionSource<bool> stopped;
    private DateTime lastWord;
    private SpeechModel download;
    private float level;
    private float angle;
    private int warning;
    private bool windowsListens;
    private bool pressed;
    private bool dragged;
    private Point pressPoint;
    private Point startLocation;

    internal DictationButton()
    {
        float scale;
        using (Graphics screen = Graphics.FromHwnd(IntPtr.Zero)) scale = screen.DpiX / 96f;
        diameter = (int)Math.Round(56 * scale);
        shadow = (int)Math.Round(6 * scale);

        Text = Program.Name;
        AccessibleName = "Start or end dictation";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        ShowInTaskbar = false;
        TopMost = true;
        Cursor = Cursors.Hand;
        int side = diameter + 2 * shadow;
        Rectangle area = Screen.PrimaryScreen.WorkingArea;
        Bounds = new Rectangle(settings.X ?? area.Right - side - 24, settings.Y ?? area.Top + area.Height / 2, side, side);
        MoveIntoView();

        var menu = new ContextMenuStrip();
        ToolStripMenuItem parakeet = AddItem(menu, "Parakeet (on this computer, private)", delegate { SetMode(Settings.Parakeet); });
        ToolStripMenuItem windows = AddItem(menu, "Windows voice typing (live)", delegate { SetMode(Settings.Windows); });
        ToolStripMenuItem openAi = AddItem(menu, "OpenAI (cloud, with your own key)", delegate { SetMode(Settings.OpenAi); });
        menu.Items.Add(new ToolStripSeparator());
        ToolStripMenuItem pause = AddItem(menu, "Pause download", delegate { if (download != null) download.Pause(); });
        AddItem(menu, "Quit", delegate { Close(); });
        menu.Opening += delegate
        {
            parakeet.Checked = settings.Mode == Settings.Parakeet;
            windows.Checked = settings.Mode == Settings.Windows;
            openAi.Checked = settings.Mode == Settings.OpenAi;
            pause.Visible = download != null;
        };
        ContextMenuStrip = menu;

        timer.Tick += delegate { Tick(); };
        WarmUp();
    }

    private static ToolStripMenuItem AddItem(ContextMenuStrip menu, string text, EventHandler click)
    {
        var item = new ToolStripMenuItem(text, null, click);
        menu.Items.Add(item);
        return item;
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams parameters = base.CreateParams;
            // Without activation, the cursor stays in the text field when you click.
            parameters.ExStyle |= Native.WsExLayered | Native.WsExNoActivate | Native.WsExToolWindow;
            return parameters;
        }
    }

    // ---- Appearance ----

    protected override void OnHandleCreated(EventArgs args)
    {
        base.OnHandleCreated(args);
        Render();
    }

    private void Render()
    {
        if (!IsHandleCreated) return;
        float value = state == ButtonState.Downloading && download != null ? download.Progress : level;
        using (Bitmap image = ButtonImage.Create(diameter, shadow, state, value, angle, warning % 4 >= 2))
            Native.SetLayeredImage(Handle, image, Location);
        // Windows makes borderless windows wider at first. The image sets the real size.
        UpdateBounds();
    }

    private void SetState(ButtonState next)
    {
        state = next;
        level = 0;
        if (next != ButtonState.Ready) timer.Start();
        Render();
    }

    private void Tick()
    {
        if (warning > 0) warning--;
        angle = (angle + 18) % 360;
        if (microphone != null)
        {
            level = Math.Max((float)Math.Sqrt(microphone.Level), level * 0.8f);
            if (DateTime.UtcNow - lastWord > MaxSilence) Finish();
        }
        if (state == ButtonState.Ready && warning == 0) timer.Stop();
        Render();
    }

    private void Warn(string text)
    {
        warning = 16;
        timer.Start();
        ShowHint(text);
    }

    private void ShowHint(string text)
    {
        hint.Show(text, this, 0, Height + 4, 5000);
    }

    // ---- Dictation ----

    private void ButtonClicked()
    {
        hint.Hide(this);
        if (state == ButtonState.Recording) Finish();
        else if (state == ButtonState.Ready || settings.Mode == Settings.Windows) Begin();
        else if (state == ButtonState.Downloading) ShowHint("Downloading the speech model: " + (int)(download.Progress * 100) + " %");
    }

    private void Begin()
    {
        if (settings.Mode == Settings.Windows)
        {
            Native.PressKeys(0x5B, 0x48); // Win + H turns Windows voice typing on and off.
            windowsListens = !windowsListens;
            return;
        }
        bool parakeet = settings.Mode == Settings.Parakeet;
        if (parakeet && !SpeechModel.IsPresent)
        {
            DownloadModel();
            return;
        }
        if (!parakeet && !OpenAi.IsReady)
        {
            Warn("OpenAI needs the environment variable OPENAI_API_KEY.");
            return;
        }
        try
        {
            microphone = new Microphone();
        }
        catch (InvalidOperationException error)
        {
            Warn(error.Message);
            return;
        }
        lastWord = DateTime.UtcNow;
        stopped = new TaskCompletionSource<bool>();
        SetState(ButtonState.Recording);
        if (parakeet) DictateLive(microphone, stopped.Task);
        else Upload(microphone, stopped.Task);
    }

    /// <summary>Loads the model right at the start, so the first dictation doesn't have to wait.</summary>
    private void WarmUp()
    {
        if (settings.Mode != Settings.Parakeet || !SpeechModel.IsPresent) return;
        // The first dictation will show an error, if there is one.
        Task.Run(() => recognizer.Recognize(new float[Microphone.Rate])).ContinueWith(t => t.Exception);
    }

    private void Finish()
    {
        microphone.Stop();
        microphone = null;
        SetState(ButtonState.Working);
        stopped.SetResult(true);
    }

    /// <summary>Types along while you are still speaking, always into the text field you are in at that moment.</summary>
    private async void DictateLive(Microphone source, Task stop)
    {
        var transcript = new Transcript();
        var typist = new Typist();
        var watcher = new InputWatcher();
        IntPtr place = Native.GetForegroundWindow();
        var field = new TextField(place);
        var ear = new Ear();
        string failure = null;
        string text = "";
        int waiting = 0;
        try
        {
            bool end;
            do
            {
                await Task.WhenAny(stop, Task.Delay(LiveInterval));
                end = stop.IsCompleted;
                float[] samples = source.Take();
                float[] audio = transcript.Add(samples);
                // Nobody speaks: the button stays on without keeping the processor busy.
                bool rest = !ear.Hears(samples) && !end;
                List<Word> words = rest || audio.Length == 0 ? new List<Word>() : await Task.Run(() => recognizer.Recognize(audio));
                IntPtr window = Native.GetForegroundWindow();
                bool switched = window != place && window != IntPtr.Zero;
                if (switched) place = window;
                if ((watcher.Poll() || switched) && typist.HasStarted)
                {
                    // The app doesn't read the text field. The last key tells whether a space is missing.
                    if (typist.CanChange || switched) typist.Hold(transcript.Hold());
                    transcript.HandOver(watcher.LeftGap ? "" : " ");
                }
                if (!rest)
                {
                    string before = text;
                    text = transcript.Update(words, end);
                    if (text != before) lastWord = DateTime.UtcNow;
                    typist.Expect(text);
                }
                if (typist.IsBehind) await TypeInto(field, window, typist, watcher);
                waiting = typist.Pending == "" ? 0 : waiting + 1;
                if (waiting == PatientPasses && !end) ShowHint("Click into a text field. Your words are waiting.");
            }
            while (!end);
            for (int i = 0; i < 10 && typist.IsBehind; i++)
            {
                await Task.Delay(100);
                IntPtr window = Native.GetForegroundWindow();
                if (watcher.Poll() || window != place) typist.Hold(transcript.Hold());
                place = window;
                await TypeInto(field, window, typist, watcher);
            }
        }
        catch (Exception error)
        {
            failure = "That didn't work: " + error.Message;
        }
        watcher.Dispose();
        if (IsDisposed) return;
        if (microphone == source)
        {
            source.Stop();
            microphone = null;
        }
        SetState(ButtonState.Ready);
        if (typist.Pending != "") Warn(ClipboardPaste.Put(typist.Pending)
            ? "There was no text field. The rest is in the clipboard: Ctrl + V."
            : "There was no text field. The rest is lost because another program blocks the clipboard.");
        else if (failure != null) Warn(failure);
        else if (!typist.HasStarted) Warn(NothingHeard);
    }

    /// <summary>Types the waiting words if the cursor is in a text field and nobody clicks or types right now.</summary>
    private static async Task TypeInto(TextField field, IntPtr window, Typist typist, InputWatcher watcher)
    {
        if (!watcher.IsCalm || !await field.IsActive(window)) return;
        // While Windows answered, the cursor may have moved.
        if (!watcher.HasNews) typist.Write(window);
    }

    /// <summary>Sends the whole dictation to OpenAI after the end.</summary>
    private async void Upload(Microphone source, Task stop)
    {
        await stop;
        float[] audio = source.Take();
        string text = "";
        string failure = null;
        try
        {
            if (audio.Length < MinSamples) failure = "That was too short.";
            else text = await Task.Run(() => Punctuation.Convert(Numbers.Convert(OpenAi.Recognize(audio))));
        }
        catch (Exception error)
        {
            failure = "That didn't work: " + error.Message;
        }
        if (IsDisposed) return;
        SetState(ButtonState.Ready);
        if (failure != null) Warn(failure);
        else if (text == "") Warn(NothingHeard);
        else if (!ClipboardPaste.Paste(text + " ")) Warn("Another program is blocking the clipboard.");
    }

    private void SetMode(string mode)
    {
        if (state == ButtonState.Recording || state == ButtonState.Working)
        {
            Warn("Please end the dictation first.");
            return;
        }
        if (windowsListens) Begin();
        settings.Mode = mode;
        settings.Save();
        if (mode == Settings.Parakeet) WarmUp();
        else Task.Run((Action)recognizer.Release);
    }

    // ---- Speech model ----

    private async void DownloadModel()
    {
        DialogResult answer = MessageBox.Show(
            "To recognize speech on this computer, the app downloads the speech model Parakeet v3 by NVIDIA once.\n\n"
            + "Size: " + SpeechModel.Megabytes + " MB from huggingface.co\nFolder: " + SpeechModel.Folder + "\n\n"
            + "After that, dictation works without internet. Download now?",
            Program.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (answer != DialogResult.Yes || download != null) return;
        download = new SpeechModel();
        SetState(ButtonState.Downloading);
        string failure = null;
        try
        {
            await Task.Run((Action)download.Download);
        }
        catch (OperationCanceledException)
        {
            failure = "Paused. The next click continues where it stopped.";
        }
        catch (Exception error)
        {
            failure = "The download failed: " + error.Message;
        }
        download = null;
        if (IsDisposed) return;
        SetState(ButtonState.Ready);
        WarmUp();
        if (failure != null) Warn(failure);
        else ShowHint("Done. Click into a text field, then click the button.");
    }

    // ---- Mouse and window ----

    protected override void OnMouseDown(MouseEventArgs args)
    {
        base.OnMouseDown(args);
        // Only an active window closes its menu when you click next to it.
        if (args.Button == MouseButtons.Right) Native.SetForegroundWindow(Handle);
        if (args.Button != MouseButtons.Left) return;
        pressed = true;
        dragged = false;
        pressPoint = Cursor.Position;
        startLocation = Location;
    }

    protected override void OnMouseMove(MouseEventArgs args)
    {
        base.OnMouseMove(args);
        if (!pressed) return;
        int dx = Cursor.Position.X - pressPoint.X;
        int dy = Cursor.Position.Y - pressPoint.Y;
        if (!dragged && Math.Abs(dx) + Math.Abs(dy) <= 6) return;
        dragged = true;
        Location = new Point(startLocation.X + dx, startLocation.Y + dy);
    }

    protected override void OnMouseUp(MouseEventArgs args)
    {
        base.OnMouseUp(args);
        if (args.Button != MouseButtons.Left || !pressed) return;
        pressed = false;
        if (!dragged)
        {
            ButtonClicked();
            return;
        }
        MoveIntoView();
        settings.X = Left;
        settings.Y = Top;
        settings.Save();
    }

    /// <summary>Brings the button back if it is outside all screens.</summary>
    private void MoveIntoView()
    {
        Rectangle area = Screen.FromRectangle(Bounds).WorkingArea;
        Location = new Point(
            Math.Max(area.Left, Math.Min(Left, area.Right - Width)),
            Math.Max(area.Top, Math.Min(Top, area.Bottom - Height)));
    }

    protected override void OnFormClosed(FormClosedEventArgs args)
    {
        timer.Stop();
        if (microphone != null) microphone.Stop();
        microphone = null;
        if (download != null) download.Pause();
        base.OnFormClosed(args);
    }
}
