# Mewgenics 新生幼猫筛选

Windows x64 实验插件，面向 **1.1.21239 指定构建**。默认仅预览。仅在同一晚亲自观察到出生事件、身份唯一且状态一致时，才会把有先天缺陷或疾病的幼猫列为候选。

> **尚未实机验证。** 自动模式调用游戏内部的 HouseCat 移除函数。社区示例验证了死亡猫清理，活幼猫的丢弃效果和重载后的结果仍待确认。可能崩溃或永久改变存档。请只在可放弃的独立测试档使用自动模式。

## 快速开始

1. 从 [Releases](https://github.com/Diligenstar/mewgenics-kitten-filter/releases) 下载测试包，解压到 `E:\miew`。当前版本把日志和开关固定在这里。
2. 双击 `00-Demo.cmd` 运行离线自测，无需安装游戏。
3. 按 [中文使用说明](使用说明.txt) 核对游戏文件，安装 [框架 v1.4.0](https://github.com/pilout/mewgenics-mod-framework/releases/tag/v1.4.0) 及本插件。
4. 双击 `01-Preview.cmd`，在游戏中过夜，再打开预览检查 ID 和原因。
5. 实验自动模式需运行 `02-Auto.cmd` 并输入 AUTO。双击 `03-Stop.cmd` 停止。切档前先停止，已执行的操作无法撤销。

## 识别与测试

- 过夜前记录房屋猫 ID，过夜中记录繁殖事件，次日比对唯一身份、14 个身体部位、纹理和两个疾病槽，操作前再次核对。
- 按部位查先天缺陷表。疾病指游戏 Disorder 类，包括可能有益的状态。普通性状、没有出生证据的新增 ID 和无法核对的个体保留。
- 使用 64 位 MinGW-w64 GCC，在 PowerShell 中运行 `.\build.ps1` 构建 DLL 和自测程序。可通过 CC 指定 gcc.exe 完整路径。构建会运行 12 个筛选用例和 5 个模拟批次。
- 可选的只读回放需要 Python 3.11+ 和 [外部存档解析器](https://github.com/accessiblefish/mewgenics-save-editor/blob/main/mewgenicseditor/parser.py)。运行 `python replay.py --parser 解析器路径 较早.savbackup 较晚.sav`。解析器文件 SHA-256 见脚本，版本不同会停止。回放只测试保留逻辑，离线数据不能证明现场出生，不能用于执行移除。
- 实机待测项目包括事件时序、房屋数据布局、出生身份字段是否稳定、丢弃效果、退出重载和停止开关。

项目使用 [AGPL-3.0](LICENSE)，第三方资料及声明见 [NOTICE.md](NOTICE.md)。本项目与游戏作者无隶属关系，未包含游戏、存档或加载器。
