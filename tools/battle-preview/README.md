# Battle HUD preview corpus

Pinned upstream: Boss Mod Reborn 7.5.8.39, source commit
https://github.com/FFXIV-CombatReborn/BossmodReborn/tree/2851935a97a0774b7a75a91376ec883aa4c65d36 (BSD-3-Clause).
The compatibility preview changes IPC delivery, not these encounter calculations.

Extract.csproj uses SDK Roslyn. It matches static catalog source path, declared
CFC, module namespace/class identity, and a unique ModuleInfo declaration.
It extracts fixed text passed to TextHints/GlobalHints; dynamic strings and
data-dependent severities are skipped. A narrow list of audited shared base
components supplies source-default hints. If an explicit action enum constant
is present in that declaration, the preview lists the action ID (rendered to a
Japanese game action name). No methods are executed by this extractor, no
timeline or live triggers are inferred. Even a callback/optional component in
the file is just a possible source example, not proof of a live trigger.

Reproduce from the pinned upstream checkout:

    dotnet run -c Release --project tools/battle-preview/Extract.csproj -- /path/to/BMR FantasiaStandalone/GuideData/catalog-ja.json.gz FantasiaStandalone/GuideData/bmr-preview-source.json.gz

The plugin additionally loads the existing verified synthetic BMR outputs in
tools/bmr-ipc-smoke/bmr-v7.5.8.39-aery.jsonl and the bundled Japanese strategy
cards for other sample texts. It plays independent examples, never an alleged
chronological rotation. The synthetic replay only contains synthetic names.
There is no live combat recording, network download, or new runtime dependency.

    dotnet run -c Release --project tools/battle-preview-smoke

All stock HUD formatting, category preferences, position, font, tone and icons
are unchanged. Preview rows always have a persistent evidence badge, cannot
play in combat/loading/PvP, and do not enter the normal notification SE path.
Actual game and controller use still require a real-client check.
