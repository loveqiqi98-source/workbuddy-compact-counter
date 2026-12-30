# WorkBuddy 压缩计数与费用悬浮窗

给 Windows 版 WorkBuddy 用的桌面小卡片：实时显示上下文压缩次数、上下文占用、Token 用量，以及**按每次请求实际模型分别估算的费用**。参考 [Codex Compact Counter v1.0.8](https://github.com/loveqiqi98-source/codex-compact-counter/releases/tag/v1.0.8) 的界面风格实现。

**只读本地数据，不联网、不上传、不修改 WorkBuddy 的任何配置。**

## 功能

- **压缩次数**：读取会话日志中的 `contextWindow` 切换事件，按事件 ID 去重。
- **上下文占用**：显示 Token 已用 / 上限及进度条。
- **多模型独立计费**：同一个会话里来回切换模型，每次请求按当时使用的模型分别计价，不会全部按最后一个模型算。
- **缓存折扣**：区分普通输入、缓存读取、Claude 的 5 分钟 / 1 小时缓存写入；未报价的请求只列调用次数和 Token，不强行套价。
- **时间周期**：今日 / 本周 / 本月 / 累计切换，分别统计当前会话与本机全部会话。
- **模型明细**：点击底部「模型明细」，查看各模型调用条数、Token、会话预估、本机预估。
- **吸附与层级**：可自由拖动，靠近 WorkBuddy 四边自动吸附；WorkBuddy 移动时跟随，被别的窗口盖住时同步沉到下层，不全局置顶；WorkBuddy 打开时自动出现，关闭时自动收起。

## 安装

需要 Windows 10/11 和 Python 3.9+（[下载地址](https://www.python.org/downloads/)，安装时勾选 **Add Python to PATH**）。

1. 克隆或下载本仓库。
2. **双击 `install.cmd`**（或右键 → 用 PowerShell 运行 `install.ps1`）。

安装脚本会自动完成：

- 探测已安装的 Python 与 `pythonw.exe`，缺少 Pillow 时自动安装
- 把程序复制到 `%LOCALAPPDATA%\Programs\WorkBuddyCompactCounter`
- 创建登录自启项 `WorkBuddy Compact Counter.cmd`
- 立即启动计数器

默认价格表会复制到安装目录的 `config.json`；**重装 / 升级不会覆盖你已经改过的 `config.json`**。

卸载：双击 `uninstall.cmd`（加 `-PurgeData` 可一并删除统计位置与状态数据）。

## 自定义价格

不同中转站、不同账户分组倍率的价格可能不同。编辑 `%LOCALAPPDATA%\Programs\WorkBuddyCompactCounter\config.json`：

```json
{
  "rates": {
    "gpt-6.3-astra": [4, 20, 0.2],
    "claude-opus-5-6": [5.2, 26, 0.26]
  }
}
```

- 单位：**人民币 / 100 万 Token**，顺序为 `[输入, 输出, 缓存读取]`。
- 键名是 WorkBuddy `models.json` 中模型 `id` 去掉 `custom-local:` 前缀后的名称（小写）。
- 只写需要覆盖的模型即可，其余沿用内置默认价；新增未内置的模型也直接加在这里。
- 修改后重启计数器生效（运行 `install.cmd` 或右键卡片 → 退出计数器后重新打开启动项）。

默认价对应 O1Key 模型广场 2026-12-30 展示价：

| 模型 | 输入 | 输出 | 缓存读取 |
|---|---:|---:|---:|
| gpt-6.3-astra | ¥4 | ¥20 | ¥0.2 |
| gpt-6.2-sol | ¥1 | ¥5 | ¥0.05 |
| gpt-6-sol | ¥1 | ¥5 | ¥0.1 |
| gpt-6-luna | ¥9.6 | ¥48 | ¥0.96 |
| claude-opus-5-6 | ¥5.2 | ¥26 | ¥0.26 |
| claude-sonnet-5-5 | ¥2.6 | ¥13 | ¥0.13 |
| claude-opus-4-7 | ¥20 | ¥100 | ¥2 |
| claude-haiku-5-5 | ¥0.13 | ¥0.65 | ¥0.013 |

## 操作说明

| 操作 | 效果 |
|---|---|
| 左键拖动卡片 | 自由移动，不自动弹回 |
| 靠近 WorkBuddy 边缘松手 | 自动吸附到该侧并跟随窗口 |
| 按住 Shift 拖动 | 强制取消吸附，停在自由位置 |
| 点击「今日 / 本周 / 本月 / 累计」 | 切换统计周期 |
| 点击「模型明细 ›」 | 弹出各模型费用明细 |
| 右上角 `···` | 暂停显示 / 重新吸附 / 退出 |
| 右上角 `×` | 本次隐藏（WorkBuddy 关闭后自动恢复） |

## 数据与隐私

读取路径仅限：

- `%USERPROFILE%\.workbuddy\workbuddy.db`（只读方式打开）
- `%USERPROFILE%\.workbuddy\projects\**\*.jsonl`
- `%USERPROFILE%\.workbuddy\models.json`（价格表由用户维护，程序不读取密钥）

状态文件（吸附位置、PID）写在 `%LOCALAPPDATA%\WorkBuddyCompactCounter`。设置环境变量 `WORKBUDDY_HOME` 可指向自定义数据目录。

## 已知限制

- 费用是**本地逐次估算**，不是平台实时账单；分组倍率、动态价格或平台优惠需自行在 `config.json` 调整。
- Claude 缓存写入默认按 1.25× / 2× 输入价估算；若中转站另有缓存写入价，需按账单校准。
- 压缩次数由 `contextWindow.previousId` 切换推断，属于估算值。
- WorkBuddy 窗口标题固定为 `WorkBuddy`，不暴露当前聊天标题，卡片跟随最近活跃会话；手动切到更早的聊天后，需等该会话有新活动才会切换。
- 仅支持 Windows（使用 Win32 API 与 GDI / Pillow 渲染）。

## 目录结构

```
.
├── install.cmd / install.ps1        # 一键安装
├── uninstall.cmd / uninstall.ps1    # 卸载
├── config.json                      # 默认价格表模板
├── requirements.txt                 # Pillow
└── src/
    ├── WorkBuddyCompactCounter.py   # Win32 悬浮窗、拖动吸附、窗口层级
    └── card_ui.py                   # 卡片绘制、用量与多模型计费
```

## 许可

MIT，见 [LICENSE](LICENSE)。
