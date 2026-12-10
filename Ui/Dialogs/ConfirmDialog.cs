using SillyTavernTray.Ui.Controls;

namespace SillyTavernTray.Ui.Dialogs;

internal enum StopChoice { Wait, Force, Cancel }

/// <summary>
/// v3 modal dialog: content on Canvas, actions in a NavRail footer separated by a
/// single 1px BorderSubtle line. No native MessageBox chrome is involved.
/// </summary>
internal sealed class ConfirmDialog : ThemedForm
{
    public enum Outcome { Confirm, Secondary, Cancel }

    private readonly Panel body;
    private readonly Panel footer;
    private readonly FlowLayoutPanel actions;

    public Outcome Result { get; private set; } = Outcome.Cancel;

    private ConfirmDialog(
        string title,
        string message,
        string primary,
        string? secondary,
        string? cancel,
        bool primaryDanger = false,
        ButtonVariant secondaryVariant = ButtonVariant.DangerAccent,
        bool secondaryDangerHover = false)
        : base(resizable: false)
    {
        Text = title;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        MaximizeBox = false;
        AccessibleName = title;

        var width = Draw.Scale(this, 440);
        var padX = Draw.Scale(this, 22);
        var bodyWidth = width - padX * 2;
        var titleHeight = TextRenderer.MeasureText(title, Typography.PageTitle).Height;
        var titleBlock = titleHeight + Draw.Scale(this, 2);
        var bodyHeight = TextRenderer.MeasureText(message, Typography.Body,
            new Size(bodyWidth, 2000), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height;
        var footerHeight = Draw.Scale(this, 58);
        var contentHeight = Draw.Scale(this, 20) + titleBlock + Draw.Scale(this, 10) + bodyHeight + Draw.Scale(this, 24);
        ClientSize = new Size(width, contentHeight + footerHeight + 2);
        BackColor = Theme.Current.Background;

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Theme.Current.Background,
            Margin = Padding.Empty
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, footerHeight));
        Controls.Add(root);

        body = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Current.Background, Margin = Padding.Empty };
        footer = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Current.NavRail, Margin = Padding.Empty };
        footer.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.Current.Border);
            e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
        };

        var titleLabel = new ThemedLabel
        {
            Text = title,
            Font = Typography.PageTitle,
            Tone = LabelTone.Primary,
            AutoSize = false,
            Location = new Point(padX, Draw.Scale(this, 20)),
            Size = new Size(bodyWidth, titleHeight + Draw.Scale(this, 4))
        };
        var messageLabel = new ThemedLabel
        {
            Text = message,
            Font = Typography.Body,
            Tone = LabelTone.Secondary,
            AutoSize = false,
            Location = new Point(padX, Draw.Scale(this, 20) + titleBlock + Draw.Scale(this, 10)),
            Size = new Size(bodyWidth, bodyHeight + Draw.Scale(this, 2))
        };
        body.Controls.Add(titleLabel);
        body.Controls.Add(messageLabel);

        actions = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };

        var secondaryButton = secondary is null ? null : DialogButton(secondary,
            secondaryVariant, secondaryDangerHover, DialogResult.None);
        var primaryButton = DialogButton(primary,
            primaryDanger ? ButtonVariant.DangerAccent : ButtonVariant.Accent, dangerHover: false, DialogResult.OK);
        var cancelButton = cancel is null ? null : DialogButton(cancel, ButtonVariant.Quiet, dangerHover: false, DialogResult.Cancel);

        if (secondaryButton is not null)
        {
            secondaryButton.Click += (_, _) =>
            {
                Result = Outcome.Secondary;
                DialogResult = DialogResult.OK;
                Close();
            };
            actions.Controls.Add(secondaryButton);
        }
        primaryButton.Click += (_, _) =>
        {
            Result = Outcome.Confirm;
            DialogResult = DialogResult.OK;
            Close();
        };
        actions.Controls.Add(primaryButton);
        if (cancelButton is not null)
        {
            cancelButton.Click += (_, _) =>
            {
                Result = Outcome.Cancel;
                DialogResult = DialogResult.Cancel;
                Close();
            };
            actions.Controls.Add(cancelButton);
        }

        AcceptButton = primaryButton;
        CancelButton = cancelButton ?? primaryButton;

        void PlaceActions()
        {
            actions.Location = new Point(
                Math.Max(Draw.Scale(this, 18), footer.ClientSize.Width - actions.Width - Draw.Scale(this, 18)),
                Math.Max(0, (footer.ClientSize.Height - actions.Height) / 2));
        }
        footer.Resize += (_, _) => PlaceActions();
        footer.Controls.Add(actions);
        root.Controls.Add(body, 0, 0);
        root.Controls.Add(footer, 0, 1);
        PlaceActions();
    }

    private ThemedButton DialogButton(string text, ButtonVariant variant, bool dangerHover, DialogResult result)
    {
        var button = new ThemedButton
        {
            Text = text,
            Variant = variant,
            PreferredHeight = 34,
            DangerHover = dangerHover,
            Margin = new Padding(Draw.Scale(this, 8), 0, 0, 0),
            DialogResult = result,
            AutoSize = false
        };
        button.Size = button.GetPreferredSize(Size.Empty);
        button.AccessibleName = text;
        return button;
    }

    public static StopChoice AskStop(IWin32Window owner, string message, string? title = null)
    {
        using var dialog = new ConfirmDialog(title ?? "服务尚未退出", message,
            primary: "继续等待", secondary: "强制结束", cancel: "取消操作");
        dialog.ShowDialog(owner);
        return dialog.Result switch
        {
            Outcome.Confirm => StopChoice.Wait,
            Outcome.Secondary => StopChoice.Force,
            _ => StopChoice.Cancel
        };
    }

    public static bool AskConfirm(IWin32Window owner, string title, string message, string primaryText, bool danger = false)
    {
        using var dialog = new ConfirmDialog(title, message, primaryText, secondary: null, cancel: "取消", primaryDanger: danger);
        dialog.ShowDialog(owner);
        return dialog.Result == Outcome.Confirm;
    }

    public static bool AskDiscardChanges(IWin32Window owner)
    {
        using var dialog = new ConfirmDialog(
            "放弃未保存的更改？",
            "你修改了部分设置但尚未保存，\n离开将还原本次更改（含外观预览）。",
            primary: "继续编辑",
            secondary: "放弃更改",
            cancel: null,
            secondaryVariant: ButtonVariant.Quiet,
            secondaryDangerHover: true);
        dialog.ShowDialog(owner);
        return dialog.Result == Outcome.Secondary;
    }

}
