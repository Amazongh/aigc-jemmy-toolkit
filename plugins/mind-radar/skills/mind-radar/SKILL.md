---
name: mind-radar
description: 打开“思维透视镜”侧边栏面板，零打扰实时查看当前对话或任意后台对话的 AI 思维过程（Thinking）、工具执行轨迹、步骤清单与后台任务动态。当用户想查看当前/其他对话的工作界面、思维链或后台进度时激活。
---

# 思维与工作透视镜（Mind Radar）

当用户希望直观查看当前对话或后台其他对话的**思维过程（Thinking）**与**工作过程（工具调用、步骤进度、后台任务）**时：

1. 直接在回复中提供一键打开右侧边栏透视面板的快捷胶囊链接：
   `[打开思维透视镜](sidecar://mind-radar/monitor/)`
2. 若用户指定了某个后台对话（如 `@[conversation:"..."]`），也可附加 `?target=<conversation-id>` 参数直接定位到该对话（全程 100% 只读，绝不打扰目标对话运行）：
   `[查看该对话实时工作台](sidecar://mind-radar/monitor/?target=<conversation-id>)`
