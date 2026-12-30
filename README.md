# WorkBuddy 压缩计数器

[**下载 Windows 安装包 · WorkBuddyCompactCounter-Setup.exe**](https://github.com/loveqiqi98-source/workbuddy-compact-counter/releases/latest/download/WorkBuddyCompactCounter-Setup.exe)　·　[发行版和 SHA256 校验值](https://github.com/loveqiqi98-source/workbuddy-compact-counter/releases/latest)

适用于 Windows 10 1809 及以上的 x64 系统和 Windows 11 x64，使用系统自带的 .NET Framework、WPF 与 Windows SQLite。无需管理员权限、Python、Pillow 或 Git。计数器为独立社区工具。

![模拟会话的悬浮窗](docs/card.png)

## 第一次使用

下载上面的 EXE，双击安装。系统可能提示发布者未知，本版本未进行代码签名。可先用 PowerShell 的 `Get-FileHash .\WorkBuddyCompactCounter-Setup.exe` 与同一发行版的 SHA256.txt 比对。不要关闭系统安全防护。

安装后程序立即启动，随用户登录自动运行。将 WorkBuddy 切到前台即可见到悬浮窗。切到其他软件、最小化或关闭 WorkBuddy 后，小窗收起并暂停统计。首次安装时若 WorkBuddy 尚未运行，会出现就绪提示。之后从开始菜单打开「WorkBuddy 压缩计数器」即可恢复隐藏的小窗。重复启动不会创建第二个计数器。

## 怎么看

- 大数字是这次会话的累计压缩次数，来自带有 previousId 的 contextWindow 切换和 compacted 标记，按会话和事件去重。该数字是根据本机日志推断的估计值。
- 绿色进度条展示上下文占用，蓝色进度条展示当前会话占本机 Token 的比例。今日、本周（周一开始）、本月按本地时间统计，累计包含所有可读记录。时间选项影响 Token 和费用。
- 上下文优先使用 WB 返回的正数用量。中转等会话的用量为零或缺失时，用当前会话最新的上下文快照或请求输入 Token 估算，标注「上下文（估算）」。压缩后等待新记录。百分比以 WB 提供的上限计算，实际服务限制可能不同。缺少上限时只显示已知用量，不猜测剩余百分比。悬停可查看数据来源。
- 单击「模型明细」查看按每次请求实际模型分别计算的用量和费用。没有报价或字段不完整的记录只统计用量。小计仅包含可计价的请求。
- v1.0.2 默认显示「累计」。在 WorkBuddy 5.14.2 上，打开旧聊天时可根据本地切换记录匹配会话，无需先发消息。显示「自动跟随」时已匹配记录。「最近活跃」表示没有可匹配的记录，按数据库最近活动时间显示，可能受后台任务影响。可在「切换」中固定指定会话，点「自动跟随」即可取消固定。
- 切换识别只用本机日志推断，不依赖官方接口。程序按约 180 毫秒间隔增量检查 logs 下最近两天的 workbuddyMainThread__*.log 文件，仅匹配开头的时间、进程 ID、会话 ID 和事件类型。首次每个文件最多检查末尾 4 MiB。日志延迟、格式变化、多窗口或并行任务都可能导致识别延迟或误判。
- 工作窗口在前台时，悬浮窗会检查并纠正被普通窗口遮挡的情况。切到其他应用后收起，不持续置顶。不扫描 WorkBuddy 界面树，不拦截点击，不跨进程绑定窗口。
- 拖动到 WorkBuddy 的任一侧松手吸附，远离边缘或按住 Shift 拖动即可自由放置。右键或点「···」可重新吸附、修改价格、隐藏或退出。小窗不全局置顶。

## 价格和升级

安装目录为 `%LOCALAPPDATA%\Programs\WorkBuddyCompactCounter`。点击「编辑价格表」，保存后先在菜单里退出再重新打开。覆盖安装保留同目录的 config.json。旧版 Python 用户可直接安装，安装器仅按旧 PID 和脚本路径检查正在运行的旧版，并替换旧版专用登录项。旧脚本和备份会留在原目录，请勿重复启动它们。

默认值取自项目原版内置的 O1Key 展示价示例，未实时同步。人民币每百万 Token，依次为输入、输出、缓存读取。可增加模型或只保留想覆盖的项目。模型名转小写并去掉 `custom-local:`。例如

```json
{"rates":{"gpt-6.3-astra":[4,20,0.2],"claude-opus-5-6":[5.2,26,0.26]}}
```

沿用原版估算规则，Claude 5 分钟与 1 小时缓存写入分别按输入的 1.25 和 2 倍估算，未分时的写入按 5 分钟算。claude-haiku-5-5 输入超过 10 万时使用原版 5 倍规则，gpt-6.3-astra 按原版精度舍入。没有缓存明细时按普通输入估算。实际费用受渠道、倍率等影响，请以账单为准。

在 Windows 设置的「应用」中卸载 WorkBuddy Compact Counter。卸载会清理启动项和程序，保留价格配置和窗口位置。彻底清除偏好时可手动删除安装目录内的 config.json 和 `%LOCALAPPDATA%\WorkBuddyCompactCounter\position.json`。

## 本地数据

程序不联网，不上传，不注入，不修改 WorkBuddy 的配置。默认从 `%USERPROFILE%\.workbuddy` 读取，也支持环境变量 WORKBUDDY_HOME。数据库 workbuddy.db 只读查询会话 ID、标题、更新时间及上下文用量，projects 下的 JSONL 仅提取事件和计费元数据，不保存消息正文，不需要 models.json 或密钥。标题用于本机显示。新增日志按偏移读取，重启时从仍在本机的日志重建。删除日志会影响累计结果。只处理以换行结尾的完整记录，超过 16 MiB 的单条记录会跳过并提示。

## 构建和测试

在 Windows x64 上从仓库根目录运行以下命令。普通用户直接下载安装包即可。

```powershell
.\build.ps1 -Test
.\build.ps1 -Test -Package -ISCC 'C:\Program Files (x86)\Inno Setup 6\ISCC.exe'
.\tests\setup.ps1
```

打包使用 Inno Setup 6.7.4。自动测试覆盖独立模拟窗口跟随和遮挡恢复、快速切换与历史用量、数据库读取频率、切换会话、重复事件、增量追加、截断、跨周期、缓存计费、价格覆盖、界面渲染和隔离安装升级卸载。源代码 ZIP 内的 install.cmd 用于打开最新安装包下载，日常使用请选择 Releases 的 EXE。

MIT 许可。部分 WPF 外观与吸附代码沿用同作者的 [Codex Compact Counter](https://github.com/loveqiqi98-source/codex-compact-counter)，保留原许可文件。
