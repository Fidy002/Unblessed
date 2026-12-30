using System;
using Godot;

namespace Unblessed;

/// What he carries and what is upon him: Defiance under his bars, then whatever works for a while. In the lower left corner the cross of the
/// controller with what it uses, health flask up, mana flask down, an item to either side, and over it the powers he took.
public sealed partial class Hud
{
    const float IconSize = 52f, IconStep = 62f;
    const float CrossSize = 220f, CrossIcon = 62f, CrossReach = 67f; // reach: from its middle to the middle of an icon

    BuffIcon defiance, arrows, oil, stunned, spent, healthFlask, manaFlask, leftItem, rightItem;
    BuffIcon[] powers, blades, ailments; // the last two by Element: on his blade, and in his flesh
    float arrowsAt = -1f;

    void MakeIcons()
    {
        defiance = new BuffIcon("Defiance", IconSize);
        arrows = new BuffIcon("Arrow", IconSize);
        oil = new BuffIcon("EmberOil", IconSize);
        stunned = new BuffIcon("Stunned", IconSize, true);
        spent = new BuffIcon("Spent", IconSize, true);
        powers = Array.ConvertAll(Enum.GetNames<Strength>(), name => new BuffIcon(name, IconSize));
        blades = new BuffIcon[Elements.Count];
        ailments = new BuffIcon[Elements.Count];
        for (Element e = 0; e < Element.None; e++) (blades[(int)e], ailments[(int)e]) = (new BuffIcon(e.ToString(), IconSize), new BuffIcon(e.ToString(), IconSize, true));
        BuffIcon Quarter(string picture) => new(picture, CrossIcon, plated: false, letters: 24);
        healthFlask = Quarter("Flask");
        manaFlask = Quarter("ManaFlask");
        leftItem = Quarter(nameof(PlayerItem.EmberOil));
        rightItem = Quarter(nameof(PlayerItem.GraveSalt));
    }

    /// To be called with every picture while he holds something that shoots. next: how far the next arrow has come, 0 to 1.
    public void Arrows(int count, float next)
    {
        arrowsAt = Clock.Now;
        arrows.Count(count, true);
        arrows.Light(count > 0);
        arrows.Ring(next);
    }

    void TickIcons(Player me)
    {
        defiance.Show(true);
        defiance.Light(me.DefianceLeft <= 0f && me.Mana >= me.Class.Defiance.Mana);
        defiance.Ring(me.DefianceLeft > 0f ? 1f - me.DefianceLeft / me.Class.Defiance.Cooldown : 0f); // fills until it is ready
        arrows.Show(Clock.Now - arrowsAt < 0.1f);
        oil.Last(me.OilLeft);
        for (Element e = 0; e < Element.None; e++)
        {
            blades[(int)e].Show(me.Blade == e && me.OilLeft <= 0f); // the oil has an icon of its own
            if (me.Ails.Has(e)) ailments[(int)e].Last(me.Ails.Left(e)); else ailments[(int)e].Gathers(me.Ails.Share(e));
        }
        stunned.Show(me.Action == PlayerAction.Stunned);
        spent.Show(me.Breath.Spent);
        for (int i = 0; i < powers.Length; i++)
        {
            powers[i].Show(me.Power((Strength)i) > 0);
            powers[i].Count(me.Power((Strength)i));
        }

        static void Left(BuffIcon icon, int count)
        {
            icon.Show(true);
            icon.Count(count, true);
            icon.Light(count > 0);
        }
        Left(healthFlask, me.Flasks);
        Left(manaFlask, me.ManaFlasks);
        Left(leftItem, me.Count(PlayerItem.EmberOil));
        Left(rightItem, me.Count(PlayerItem.GraveSalt));
    }

    void DrawIcons()
    {
        var at = new Vector2(66f, 168f);
        defiance.Draw(this, at);
        // Whatever is there closes up to the left, after a gap.
        at.X += IconStep + 18f;
        void Next(BuffIcon icon)
        {
            if (!icon.Visible) return;
            icon.Draw(this, at);
            at.X += IconStep;
        }
        Next(arrows);
        Next(oil);
        foreach (BuffIcon icon in blades) Next(icon);
        foreach (BuffIcon icon in ailments) Next(icon);
        Next(stunned);
        Next(spent);
        at = new Vector2(66f, Size.Y - 298f);
        foreach (BuffIcon icon in powers) Next(icon);

        const float half = CrossSize * 0.5f;
        var middle = new Vector2(40f + half, Size.Y - 40f - half);
        Color line = Palette.Bone.Dim(0.45f);
        DrawCircle(middle, half, Palette.Shadow.Dim(0.8f), true, -1f, true);
        DrawTextureRect(BuffIcon.Picture("Ring"), new Rect2(middle - Vector2.One * (half * 1.1f), Vector2.One * (CrossSize * 1.1f)), false, line); // the ring in the picture is a little smaller than the picture
        foreach (float turn in new[] { 45f, -45f })
        {
            Vector2 way = Vector2.Up.Rotated(turn * Mathx.Rad) * (half - 2f);
            DrawLine(middle - way, middle + way, line, 2.5f, true);
        }
        healthFlask.Draw(this, middle + Vector2.Up * CrossReach);
        manaFlask.Draw(this, middle + Vector2.Down * CrossReach);
        leftItem.Draw(this, middle + Vector2.Left * CrossReach);
        rightItem.Draw(this, middle + Vector2.Right * CrossReach);
    }
}
