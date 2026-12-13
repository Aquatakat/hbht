using HBHT.Plugins;
using HBHT.Plugins.Records;

namespace HBHT.Core.Ui;

/// <summary>
/// The intro cards (<c>Title.CardsFrame</c>, <c>0x8001b614</c> in 1.0), which <c>Title.Frame</c> plays over black as the console starts
/// and each time the game goes back to the title: the title record's (<see cref="TitleRecord.Cards"/>), each fading in, holding and
/// fading out (<c>Title.CardFade</c>, <c>0x8001b250</c>). The title's music starts with them. The runtime draws <see cref="Card"/> at
/// <see cref="Alpha"/>.
/// </summary>
/// <param name="cards">The cards, in order. With none they've ended at once.</param>
/// <remarks>
/// <para>
/// Each card fades in by 15 a tick, so it's whole on its 17th, holds (in the base game 30 ticks for the first and 120 for the rest), fades out by 15 over 17
/// ticks and stays black until 36 ticks after it began to fade out; the next starts on the tick after. They step once a pad event,
/// which the controller's thread pushes once a 60 Hz retrace, so a tick each whatever the frame rate: the base game's are 775 ticks in all, about 13 s.
/// </para>
/// <para>
/// The N64 logo isn't animated: the camera goes round it, looking at its origin, by the card's turn a tick from 0
/// (<c>Title.LogoAngle</c>, <c>0x800daebc</c>): 2°, so 0.96 of a turn over the card.
/// </para>
/// <para>
/// Nothing reads the buttons on the cards, so the original's can't be skipped. The port lets them be when there's a saved game
/// (<see cref="Skippable"/>), the user's choice: A, B or Start goes straight to the title, and the title's music, which swells as
/// the cards end, skips on as far (<see cref="Skipped"/>).
/// </para>
/// </remarks>
public sealed class IntroCards(IReadOnlyList<TitleCard> cards, bool skippable)
{
    /// <summary>How much a card's alpha changes a tick as it fades in and out.</summary>
    public const int FadeStep = 15;

    /// <summary>How long a card is black after it has faded out, counted from when it began to: 36 ticks, so 19 after.</summary>
    public const int DarkTicks = 36;

    /// <summary>Where a scene's caption is, such as "Licensed by Nintendo": centred across, its top at 190.</summary>
    public const int CaptionTop = 190;

    /// <summary>
    /// A text's lines in the slim font, each centred across (<c>Title.LegalLine</c>, <c>0x8001b928</c>): from y 59, 9 a line, and 5 more
    /// after the lines that end a paragraph.
    /// </summary>
    public const int TextTop = 59, TextPitch = 9, TextGap = 5;

    /// <summary>How long the cards take, in ticks: each fades in over 17, holds, and is dark 36 from its fade out.</summary>
    public int Ticks { get; } = cards.Sum(c => 255 / FadeStep + c.Hold + DarkTicks);

    private enum Phase { In, Hold, Out }

    private int _index;
    private Phase _phase;
    private int _ticks;
    private int _played;

    /// <summary>Whether A, B or Start skips them: with a saved game to load.</summary>
    public bool Skippable { get; } = skippable;

    /// <summary>The card showing, or null once they've ended.</summary>
    public TitleCard? Card => _index < cards.Count ? cards[_index] : null;

    /// <summary>How opaque the card is, 0 to 255.</summary>
    public int Alpha { get; private set; }

    /// <summary>The angle of a scene's camera round it, in degrees.</summary>
    public float SceneAngle { get; private set; }

    /// <summary>Whether the last card has gone.</summary>
    public bool Ended => _index >= cards.Count;

    /// <summary>The ticks the cards had left when they were skipped, or 0 if they played through.</summary>
    public int Skipped { get; private set; }

    /// <summary>A tick of the card showing (<c>Title.CardFade</c>): its fade in, its hold, its fade out and the black after.</summary>
    public void Step()
    {
        if (Card is not { } card)
            return;
        _played++;
        if (card is SceneCard { Turn: var turn })
        {
            SceneAngle += turn;
            if (MathF.Abs(SceneAngle) > 360)
                SceneAngle -= MathF.CopySign(360, SceneAngle);
        }
        _ticks++;
        switch (_phase)
        {
            case Phase.In:
                Alpha = Math.Min(255, Alpha + FadeStep);
                if (Alpha == 255)
                    (_phase, _ticks) = (Phase.Hold, 0);
                break;
            case Phase.Hold:
                if (_ticks >= card.Hold)
                    (_phase, _ticks) = (Phase.Out, 0);
                break;
            case Phase.Out:
                Alpha = Math.Max(0, Alpha - FadeStep);
                if (_ticks >= DarkTicks)
                {
                    _index++;
                    (_phase, _ticks, Alpha, SceneAngle) = (Phase.In, 0, 0, 0);
                }
                break;
        }
    }

    /// <summary>A press: A, B or Start ends the cards if they can be skipped. True if it did.</summary>
    public bool Press(MenuAction action)
    {
        if (!Skippable || action is not (MenuAction.Accept or MenuAction.Back or MenuAction.Start))
            return false;
        Skipped = Ticks - _played;
        _index = cards.Count;
        Alpha = 0;
        return true;
    }
}
