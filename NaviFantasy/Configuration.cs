using System;
using Dalamud.Configuration;

namespace NaviFantasy;

[Serializable]
public class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 4;

    /// <summary>Fairy size multiplier. 0.30 is the default size.</summary>
    /// <summary>The fairy takes the place of your Road Sparrow minion.</summary>
    public bool MinionAsNavi { get; set; } = false;

    /// <summary>The fairy minion visits whoever has you targeted, and comes back when they stop.</summary>
    public bool FlyToWatcher { get; set; } = false;

    /// <summary>Which of the sparrow's animations the fairy model always plays (1 to 3). 0 = as the game does.</summary>
    public int MinionAnimation { get; set; }

    /// <summary>Language of everything the plugin says and shows.</summary>
    public NaviLanguage Language { get; set; } = NaviLanguage.Portuguese;

    /// <summary>She warns you when your HP drops below this percentage.</summary>
    public int HpAlertPercent { get; set; } = 40;

    /// <summary>She warns you when your MP drops below this percentage.</summary>
    public int MpAlertPercent { get; set; } = 30;

    /// <summary>(Healers) she tells you when an ally is below this HP percentage.</summary>
    public int AllyHealPercent { get; set; } = 60;

    /// <summary>Remind about daily Duty Roulettes that are still pending.</summary>
    public bool RemindDailies { get; set; } = true;

    /// <summary>Roulette ids to monitor. Null = the default set (the ones a max-level character normally sees).</summary>
    public System.Collections.Generic.List<uint>? DailyRouletteIds { get; set; }

    /// <summary>Warn about unread letters in the Moogle mailbox.</summary>
    public bool RemindMail { get; set; } = true;

    /// <summary>How long each message stays on screen, in seconds (3 to 10).</summary>
    public int SpeechSeconds { get; set; } = 5;

    /// <summary>The fairy takes the place of your chocobo companion (only on your screen).</summary>
    public bool ChocoboAsNavi { get; set; } = false;

    /// <summary>The fairy's name. Blank = "Navi".</summary>
    public string FairyName { get; set; } = string.Empty;

    /// <summary>The fairy's colour, "#RRGGBB". Blank = the original one.</summary>
    public string ColorHex { get; set; } = string.Empty;

    /// <summary>Draw the fairies of paired players who use the Penumbra mod.</summary>
    public bool ShowOtherFairies { get; set; } = false;

    /// <summary>Where the user put the generated mod folder.</summary>
    public string PenumbraModPath { get; set; } = string.Empty;

    /// <summary>Random id written into your mod, so it is never taken for another player's.</summary>
    public string ModOwnerId { get; set; } = string.Empty;

    /// <summary>Volume of her "Hey!", in percent. Never silent: the lowest is 10.</summary>
    public int Volume { get => volume; set => volume = Math.Clamp(value, MinVolume, 100); }
    public const int MinVolume = 10;
    private int volume = 60;

    /// <summary>Fight tips only against bosses and special FATE enemies.</summary>
    public bool TipsOnlyAgainstBosses { get; set; } = false;

    public string DisplayName => string.IsNullOrWhiteSpace(FairyName) ? "Navi" : FairyName.Trim();

    // ---------------------------------------------------------------- boss helper (each part can be switched on/off)
    public bool BossHelperEnabled { get; set; } = true;
    public bool AlertUpcoming { get; set; } = true;
    public bool AlertDanger { get; set; } = true;
    public bool AlertRaidwide { get; set; } = true;
    public bool AlertBusters { get; set; } = true;
    public bool LearningEnabled { get; set; } = true;       // the fairy learns each boss from the fights
    public bool LearnedPredictions { get; set; } = true;    // ...and announces attacks before they start

    /// <summary>Short kind messages when your character goes down.</summary>
    public bool SupportMessages { get; set; } = true;

    /// <summary>HP/MP, healer and tank alerts only while fighting a boss (the boss-fight tips always are).</summary>
    public bool CombatAlertsOnlyInBossFights { get; set; } = false;

    /// <summary>Every 1h11 she reminds you to eat and drink.</summary>
    public bool RemindHydration { get; set; } = true;
}
