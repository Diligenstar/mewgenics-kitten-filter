# 桌面程序资料

桌面版在内存中解析 SQLite 表、LZ4 块和猫数据。格式参考 [SQLite 文件规范](https://www.sqlite.org/fileformat2.html)、[MewTree](https://github.com/TotSamiyMorzh/mewgenics-mewtree) 和下列社区资料。路径参考 [Steam Cloud 文件定义](https://steamdb.info/app/686060/ufs/)。疾病中文说明为参考译名。未包含游戏、存档或加载器。

# 来源与许可

本项目源码采用 GNU AGPL v3。disorders.h 中的 125 个游戏标识符整理自 [accessiblefish/mewgenics-save-editor](https://github.com/accessiblefish/mewgenics-save-editor) 的 gamedata/abilities/disorder.json，原项目采用 AGPL v3。仅提取键名，未包含描述和图像。

运行接口参考 [pilout 的加载器](https://github.com/pilout/mewgenics-mod-framework)、[Quick Cleanup 的房屋组件说明](https://github.com/Pseudonym-Tim/mewgenics-quick-cleanup) 和 [Cat Bridge](https://github.com/z3ndroot/mewgenics-cat-bridge)。第三方程序需另行取得。

繁殖调用特征、缺陷 ID 及结构布局参考 [UnnaturalSelection](https://github.com/GiacomoAru/UnnaturalSelection)，以下保留上游许可。

MIT License

Copyright (c) 2026 Geco
Copyright (c) polymeric. All rights reserved.
Copyright (c) 2026 Z3nd
Copyright (c) 2026 Combat Roster Panel authors

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.


## MewTree

MIT License

Copyright (c) 2026 MewTree authors

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.

## 1.2beta 独立存档与 Tink

- [1.2 测试版更新说明](https://steamdb.info/patchnotes/27098501/) 记录了独立存档参数 `-savefilename` 与三个槽位的命名方式。
- [Tink 的接收条件和奖励](https://mewgenics.wiki.gg/wiki/Tink) 与 [NPC 奖励数据](https://mewgenics.wiki.gg/wiki/Module%3AGon/npc_favor_unlocks) 用于核对原版奖励顺序、条件和数值。
- [Mewgenics Cat Manager 的状态位](https://github.com/RoboticsEngin33r97/Mewgenics-Cat-Manager/blob/HEAD/src/CatManager.Core/Models/Enums.cs) 与 [NPC 记录格式](https://github.com/RoboticsEngin33r97/Mewgenics-Cat-Manager/blob/HEAD/src/CatManager.SaveParser/Records/StateReaders.cs) 用于交叉核实。桌面版单独实现了 1.2beta 版本检查、记录解析、更新与回读。
- 仅为新建临时副本调用系统的 Windows SQLite。原始存档由程序读取到内存中，使用独立解析器核对记录。程序不调用第三方编辑器。
