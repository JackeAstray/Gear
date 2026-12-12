# Localization

## New format

```text
Assets/Gear/Resources/Localization/
  zh-CN.asset
  en-US.asset
  ru-RU.asset
  ja-JP.asset
```

Each asset is a `LocalizationTable`:

```csharp
table.SetEntries("ko-KR", new[]
{
    new LocalizationEntry { key = "ui.start_game", text = "게임 시작" },
});
```

Adding a locale only requires a new table asset. No enum or generated class change is needed.

## Runtime API

```csharp
string text = LanguagesSystem.GetOrInstance().GetText("ui.start_game");
string formatted = LanguagesSystem.GetOrInstance().GetText("ui.kill_count", 3);
LanguagesSystem.GetOrInstance().SetLocale("en-US");
```

Fallback order: current locale -> `FallbackLocale` (default `zh-CN`).

`UIText` supports both the new string key and the legacy numeric ID:

```csharp
text.SetKey("ui.start_game");
text.SetNumber(100001); // legacy
```

`LanguagesContainer` is kept only as a migration fallback when no `LocalizationTable` exists.

## Assets and workflow

- `LocalizedAudio` / `LocalizedPrefab` / `LocalizedVideo` load from
  `Resources/Localization/Assets/{locale}/{key}`.
- `LocalizationAssetLoader.LoadAsync<T>` uses Addressables when available, then falls back to Resources.
- `GearRTLMirror` mirrors a layout for RTL locales and unmirrors TMP text.
- `Gear/Localization/Export CSV...` / `Import CSV...` provide the translation workflow.
