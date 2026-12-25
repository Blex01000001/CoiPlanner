namespace CoiPlanner.Services;

/// <summary>資源儀表板語音提示（連上／斷線）的設定，存在瀏覽器 <see cref="StorageKeys.Speech"/>；不屬於規劃檔。</summary>
public sealed class SpeechSettings
{
    public const double DefaultVolume = 0.5;

    /// <summary>是否唸出提示。</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>音量 0～1。</summary>
    public double Volume { get; set; } = DefaultVolume;

    /// <summary>音調 0～2（1＝正常）。</summary>
    public double Pitch { get; set; } = 1;

    /// <summary>語速 0.1～10（1＝正常）；介面只開放 0.5～2。</summary>
    public double Rate { get; set; } = 1;

    /// <summary>口音（BCP 47 語言碼，例如 en-US 美式、en-GB 英式；清單見 <see cref="Accents"/>）；空字串＝美式。</summary>
    public string Accent { get; set; } = "";

    /// <summary>可選的英文口音（語言碼）。排在前面的是最常見的。</summary>
    public static readonly IReadOnlyList<string> Accents = ["en-US", "en-GB", "en-AU", "en-IN", "en-CA", "en-IE", "en-ZA", "en-NZ"];

    /// <summary>指定的語音（voiceURI，限定在該口音內挑）；空字串＝自動挑該口音的語音。</summary>
    public string Voice { get; set; } = "";

    public SpeechSettings Clone() => (SpeechSettings)MemberwiseClone();

    /// <summary>把數值限制在合法範圍（存檔壞掉或手改時用）。</summary>
    public SpeechSettings Normalize()
    {
        Volume = Math.Clamp(double.IsNaN(Volume) ? DefaultVolume : Volume, 0, 1);
        Pitch = Math.Clamp(double.IsNaN(Pitch) ? 1 : Pitch, 0, 2);
        Rate = Math.Clamp(double.IsNaN(Rate) ? 1 : Rate, 0.1, 10);
        Voice ??= "";
        Accent = Accents.Contains(Accent) ? Accent : "";
        return this;
    }
}

/// <summary>語音設定的目前值：啟動時從瀏覽器讀一次，改了就存回去。設定面板與儀表板頁共用。</summary>
public sealed class SpeechSettingsStore(BrowserStorage storage)
{
    private bool _loaded;

    public SpeechSettings Current { get; private set; } = new();

    public async Task InitAsync()
    {
        if (_loaded)
            return;
        _loaded = true;
        Current = (await storage.GetJsonAsync(StorageKeys.Speech, new SpeechSettings())).Normalize();
    }

    public async Task SaveAsync(SpeechSettings settings)
    {
        Current = settings.Clone().Normalize();
        await storage.SetJsonAsync(StorageKeys.Speech, Current);
    }
}
