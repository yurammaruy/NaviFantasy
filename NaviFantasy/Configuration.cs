using System;
using Dalamud.Configuration;

namespace NaviFantasy;

[Serializable]
public class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 3;

    /// <summary>Fairy size multiplier. 0.30 is the default size.</summary>
    public float Scale { get; set; } = 0.30f;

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

    // ---------------------------------------------------------------- boss helper (each part can be switched on/off)
    public bool BossHelperEnabled { get; set; } = true;
    public bool RadarWindowVisible { get; set; } = true;
    public bool RadarShowAreas { get; set; } = true;
    public bool RadarFloorOverlay { get; set; } = false;
    public bool RadarShowSafeSpots { get; set; } = true;   // green marks: where you were safe last time
    public bool RadarOnMinimap { get; set; } = true;       // draw the radar on top of the game's minimap
    public bool RadarOnlyInBossFights { get; set; } = true;
    public bool MinimapRotates { get; set; } = false;      // the game's minimap turns with the camera (many players keep it fixed, north up)
    public int MinimapOffsetX { get; set; } = 0;           // fine adjustment, in pixels
    public int MinimapOffsetY { get; set; } = 0;
    public int MinimapRadiusPercent { get; set; } = 100;
    public bool MinimapShowGuide { get; set; } = false;    // a ring that shows where the radar sits (to line it up)
    public int RadarRangeMeters { get; set; } = 30;
    public int RadarSizePixels { get; set; } = 220;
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
