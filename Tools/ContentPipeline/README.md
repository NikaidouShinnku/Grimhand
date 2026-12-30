# 卡图与音效的生成脚本

- `card_art/`：把 Dungeon Crawl Stone Soup 的 CC0 图标统一调色、加背景，生成 `Resources/CardArt` 与 `Resources/MapIcons`。`bad.json` 是授权不明而排除的图标。
- `sound/synth.py <输出目录>`：用 Freedoom 音效加合成层生成 `Resources/BattleSfx`。设置环境变量 `FREEDOOM` 指向其 sounds 目录。

脚本里的素材路径需要按本机位置修改。授权说明见 `Assets/StreamingAssets/THIRD_PARTY_NOTICES.txt`。
