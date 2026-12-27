namespace Fantasia;

// A dedicated temporary profile, not a fork or a modification of the provider's quest data.
// The profile uses the provider's documented configuration sections.
internal static class FantasiaQuestionableProfile
{
    public const string Patch = """
        {
          "General": {
            "CombatModule": "None",
            "CombatPluginRemoved": false,
            "DontSkipCutscenes": true,
            "ConfigureTextAdvance": true,
            "SkipSniping": false,
            "ClearTimeManeuvers": false,
            "ClaimMail": false,
            "RunNoviceHall": false,
            "SendRetainers": false,
            "RetainersOnStart": false,
            "RetainersAtBell": false
          },
          "Duties": {
            "RunInstancedContentWithAutoDuty": false,
            "SetAsideManualDuties": false,
            "CatchUpForStory": false,
            "WhitelistedDutyCfcIds": []
          },
          "SinglePlayerDuties": {
            "RunSoloInstancesWithBossMod": false,
            "RetryOnFailure": false,
            "WhitelistedSinglePlayerDutyCfcIds": []
          }
        }
        """;

    public static string? QuestId(uint excelId) => excelId is > 65536 and < 131072
        ? (excelId & 0xffff).ToString(System.Globalization.CultureInfo.InvariantCulture) : null;
}

