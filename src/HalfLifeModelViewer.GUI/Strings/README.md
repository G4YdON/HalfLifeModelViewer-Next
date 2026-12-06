# 界面文案资源

界面文案只维护英文与简体中文两套：

- `en-US/Resources.resw`
- `zh-CN/Resources.resw`

两个文件的键集合必须完全一致，值不能为空；同一键的 `{0}`、`{1}` 等格式化占位符也必须一致。
`tests/HalfLifeModelViewer.Core.Tests/LocalizationTests.cs` 会在 `dotnet test` 时检查这三项，缺键或占位符不一致会直接失败。

## 使用方式

- XAML 用 `x:Uid`，属性名写在资源键后缀里：`Text` 用 `.Text`，`Content` 用 `.Content`，
  `InfoBar` 用 `.Title` / `.Message`。不要为 `x:Uid` 再保留一份英文 `Text` 回退。
- C# 用 `Services/Strings.Get(key)` / `Strings.Format(key, args)`，不要拼接完整句子。
- 资源键按区域加前缀：`App_`、`Main_`、`Nav_`、`Settings_`、`Camera_`、`Scene_`、`Sequence_`、
  `Texture_`、`Bone_`、`Dialog_`、`Status_`、`Common_` 等。
- 新增一条文案时同时改两个 `.resw`，然后运行 `dotnet test`。

## 语言选择

`AppSettings.Language` 支持 `System`、`zh-CN`、`en-US`。默认 `System`：中文系统显示简体中文，
其余系统显示英文。`Program.Main` 在 `Application.Start` 之前设置
`Microsoft.Windows.Globalization.ApplicationLanguages.PrimaryLanguageOverride`；设置页切换语言后
需要重启进程才能生效，界面会显示“需要重启”的 InfoBar。

## 术语表

| 英文 | 中文 | 说明 |
| --- | --- | --- |
| Bone | 骨骼 | 界面统一译作“骨骼”，不保留英文 |
| Body Part | 身体部位 | |
| Bone Controller | 骨骼控制器 | |
| Attachment | Attachment | GoldSrc 格式术语，不翻译；导航、页标题与字段名也统一写 Attachment |
| Hitbox | 碰撞盒 | |
| Hitgroup | 打击组 | |
| Sequence | 动画 | 界面统一用“动画” |
| Sequence Event | 动画事件 | |
| Texture | 纹理 | 统一用“纹理”，不写“贴图”；`UV 贴图` 作为固定组合保留 |
| Skin Family | 皮肤族 | |
| Model Header | 模型头 | |
| Bounds | 边界 | |
| QC / QC String | QC / QC 代码 | GoldSrc 脚本语法，代码内容不翻译 |
| Flags | 标志 | |
| Model Flag | 保持原样 | `Rocket Trail`、`Grenade Smoke`、`Force Skylight` 等 GoldSrc 模型标志名不翻译 |
| Texture Flag | 保持原样 | `Chrome`、`Additive`、`Transparent`、`Flat Shade`、`Fullbright`、`Mipmaps`、`Alpha` 等 GoldSrc 标志名不翻译 |
| FPS / MSAA / UV / BMP / Mipmap | 保持原样 | 技术缩写 |
| Activity | 活动 | 下拉框里的 `ACT_*` 数据保持原样 |

样式约定：中文用全角标点，英文用半角标点；错误提示以“失败：原因”的形式给出；数量与文件路径
保持数字/原文，不翻译；英文数量文案使用单独的单数/复数键（如 `Dialog_UnsavedModelsHeader_One`）。
