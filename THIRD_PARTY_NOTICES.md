# 参考资料与第三方声明

以下信息用于追溯技术来源。上游的 Apache License 2.0 文本和 NOTICE 原文分别保存在 [Apache-2.0.txt](Apache-2.0.txt) 和 [zeal-NOTICE.txt](zeal-NOTICE.txt)。原文中的「本仓库」指对应的上游项目。这些第三方声明不为本项目的新增代码另行指定许可证。

## 上游来源

- [wangshub/wechat_jump_game](https://github.com/wangshub/wechat_jump_game) · Copyright wangshub and contributors · [Apache License 2.0](https://github.com/wangshub/wechat_jump_game/blob/master/LICENSE)。这是选台与按压测距思路的早期来源。
- [zeal-up/wechat_jump_game](https://github.com/zeal-up/wechat_jump_game) · 维护者 zeal · [Apache License 2.0](https://github.com/zeal-up/wechat_jump_game/blob/main/LICENSE) · [上游 NOTICE](https://github.com/zeal-up/wechat_jump_game/blob/main/NOTICE)。开发时阅读了该项目的 Python 检测器，参考了顶面和白点定位方法。对应的 C# 实现更换了颜色筛选、坐标尺度、近距离平台判断和中心高度计算。

## 开发时提供的参考包

DeepSeek 方案以本地压缩包 `wechat_jump_win.zip` 提供，没有可核实的独立发布地址。参考范围包括 `wechat_jump_auto/win_jump.py`、`wechat_jump_auto/jump_auto.py` 和随附的 `wechat_jump_game-main/detector.py`。具体参考点见 [README](README.md#参考与致谢)。

随包提供的 `detector.py` 与开发时取得的 zeal 项目副本逐字节一致。对应文件的 SHA-256 为 `989e1c02e25d446b41308b3a12ebc00abfcb77c213339c057ffcfa25917436f3`。这仅用于标识开发时参考的版本。

本项目的程序无需加载这些 Python 文件。微信及「跳一跳」相关名称用于标识兼容的应用和游戏，项目与微信官方无隶属关系。
