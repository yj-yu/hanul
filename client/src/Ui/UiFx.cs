using System;
using Godot;

namespace Hanul.Client.Ui;

/// <summary>
/// The motion of the UI: panels that pop in, toasts that slide, buttons that lift under the mouse and squash when
/// pressed, values that tick up. Presentation only; nothing here reads or writes the simulation.
/// </summary>
public static class UiFx
{
    /// <summary>True while a screenshot run wants still pictures: tweens jump to their end state.</summary>
    public static bool Still { get; set; }

    /// <summary>Pops a control in: a fade from clear and a small overshoot from 94% scale.</summary>
    public static Tween? PopIn(Control control, double delay = 0)
    {
        ArgumentNullException.ThrowIfNull(control);
        control.PivotOffset = control.Size / 2f;
        if (Still)
        {
            control.Modulate = Colors.White;
            control.Scale = Vector2.One;
            return null;
        }

        control.Modulate = new Color(1f, 1f, 1f, 0f);
        control.Scale = new Vector2(0.94f, 0.94f);
        Tween tween = control.CreateTween().SetParallel();
        tween.TweenProperty(control, "modulate:a", 1f, 0.16).SetDelay(delay);
        tween.TweenProperty(control, "scale", Vector2.One, 0.28).SetDelay(delay).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        return tween;
    }

    /// <summary>Slides a control in from an offset while it fades up.</summary>
    public static Tween? SlideIn(Control control, Vector2 from, double delay = 0, double seconds = 0.3)
    {
        ArgumentNullException.ThrowIfNull(control);
        Vector2 home = control.Position;
        if (Still)
        {
            control.Modulate = Colors.White;
            return null;
        }

        control.Position = home + from;
        control.Modulate = new Color(1f, 1f, 1f, 0f);
        Tween tween = control.CreateTween().SetParallel();
        tween.TweenProperty(control, "position", home, seconds).SetDelay(delay).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(control, "modulate:a", 1f, seconds * 0.7).SetDelay(delay);
        return tween;
    }

    /// <summary>A quick scale punch, for a value that just changed or a slot that just became ready.</summary>
    public static void Punch(Control control, float amount = 0.12f)
    {
        ArgumentNullException.ThrowIfNull(control);
        if (Still)
        {
            return;
        }

        control.PivotOffset = control.Size / 2f;
        control.Scale = new Vector2(1f + amount, 1f + amount);
        control.CreateTween().TweenProperty(control, "scale", Vector2.One, 0.25).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
    }

    /// <summary>Wires the hover lift, the press squash and the click sounds into a button.</summary>
    public static void Juicy(BaseButton button)
    {
        ArgumentNullException.ThrowIfNull(button);
        Tween? hover = null;
        void To(Vector2 scale, double seconds)
        {
            hover?.Kill();
            button.PivotOffset = button.Size / 2f;
            hover = button.CreateTween();
            hover.TweenProperty(button, "scale", scale, seconds).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        }

        button.MouseEntered += () =>
        {
            if (!button.Disabled)
            {
                To(new Vector2(1.04f, 1.04f), 0.15);
                GameAudio.Play("tick_001", -16f, 40);
            }
        };
        button.MouseExited += () => To(Vector2.One, 0.15);
        button.ButtonDown += () => To(new Vector2(0.97f, 0.97f), 0.06);
        button.ButtonUp += () => To(button.IsHovered() ? new Vector2(1.04f, 1.04f) : Vector2.One, 0.12);
        button.Pressed += () => GameAudio.Play("click_003", -8f, 40);
    }
}
