namespace Khepri
{
    public enum Tone { Active, Off, Warn, Info }

    /// <summary>One status card in the overlay.</summary>
    public sealed class Line
    {
        public string Title;
        public string Detail;
        public Tone Tone;
        public float Bar = -1f;   // 0..1 progress bar, or -1 for none
        public string Tag;        // text for the tag on the right (null = the tone's word)

        public static Line Active(string title, string detail, float bar = -1f) =>
            new Line { Title = title, Detail = detail, Tone = Tone.Active, Bar = bar };

        public static Line Off(string title) =>
            new Line { Title = title, Detail = "paused", Tone = Tone.Off };

        public static Line Warn(string title, string detail, float bar = -1f) =>
            new Line { Title = title, Detail = detail, Tone = Tone.Warn, Bar = bar };

        public static Line Info(string title, string detail, float bar = -1f) =>
            new Line { Title = title, Detail = detail, Tone = Tone.Info, Bar = bar };
    }
}
