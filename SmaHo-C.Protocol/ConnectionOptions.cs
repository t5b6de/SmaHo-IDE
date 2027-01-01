namespace SmaHo_C_IDE.Protocol
{
    /// <summary>Wartezeiten. Die Vorgaben gelten für die echte Steuerung, kürzere sind für Tests gedacht.</summary>
    public sealed record ConnectionOptions
    {
        public TimeSpan ConnectTimeout { get; init; } = TimeSpan.FromSeconds(5);

        /// <summary>Vom Senden bis zur vollständigen Antwort; Ereignisse dazwischen verlängern die Zeit nicht.</summary>
        public TimeSpan AnswerTimeout { get; init; } = TimeSpan.FromSeconds(1);

        /// <summary>Versuche je Befehl, einschließlich des ersten.</summary>
        public int Attempts { get; init; } = 5;

        /// <summary>So lange darf nach einem Fehlschlag keine Antwort mehr kommen, bevor der nächste Befehl gesendet wird.</summary>
        public TimeSpan SettleTime { get; init; } = TimeSpan.FromMilliseconds(200);

        /// <summary>Nach dieser Pause kommt der Rest eines angefangenen Pakets nicht mehr.</summary>
        public TimeSpan PacketGap { get; init; } = TimeSpan.FromMilliseconds(300);
    }
}
