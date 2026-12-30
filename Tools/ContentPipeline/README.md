# 卡图与音效的生成脚本

- `card_art/`：把 Dungeon Crawl Stone Soup 的 CC0 图标统一调色、加背景，生成 `Resources/CardArt` 与 `Resources/MapIcons`。`bad.json` 是授权不明而排除的图标。
- `sound/synth.py <输出目录>`：用 Freedoom 音效加合成层生成 `Resources/BattleSfx`。设置环境变量 `FREEDOOM` 指向其 sounds 目录。
- `ui_skin/`：`make_ui_skin.py <素材包目录> <Resources 目录>` 生成 `Resources/UiSkin` 与镂空后的 `Resources/CardFrames`；`make_fonts.py <工程根目录> <Resources/Fonts>` 从 Noto SC 与 Cinzel 裁出游戏字体（新增生僻字后要重跑）。
- `localization/`：`menu_zh.py` 生成中文菜单按钮，`patches_en.py` 生成英文界面里盖住底图中文的标题贴图，输出到 `Resources/Localization/Art`。
- 英文词表是 `Resources/Localization/en.txt`，每行「中文<Tab>英文」，`{}` 代表可变内容。改中文文案后要同步加一行。

脚本里的素材路径需要按本机位置修改。授权说明见 `Assets/StreamingAssets/THIRD_PARTY_NOTICES.txt`。
