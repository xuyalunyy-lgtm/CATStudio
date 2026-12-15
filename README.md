# CATStudio 增强组件

日常启动请用上一级工程目录的 CATStudio.exe 或 日志助手.exe。此仓库只保存增强组件、src 和配置快照，不含厂商运行库、抓包及个人收藏。请勿从这里直接运行 CATStudio.exe。

在工程根目录执行 `powershell.exe -NoProfile -File .\CAT-History\Switch-Version.ps1 v1.3`。可将版本换为 baseline、v1.0、v1.1、v1.2。退出程序后切换，每次备份被替换的组件至 CAT_Daily/Backups。切换不会覆盖现场配置或工作日志。baseline 早于结构整理，恢复原版的四个源码和两个旧组件。

在 CAT-History 中修改 CAT_Daily/Source 后运行 .\CAT_Daily\Build.ps1 编译并自检。提交时包括编译产物。版本切换读取已打标签的快照。工程根目录中的同名源码为部署副本。

- v1.0 共用 CAT-Tips.exe，原程序前台用 Ctrl+Shift+L，冲突时双击托盘图标。
- v1.1 搜索和屏蔽按正文匹配。Ctrl+B 切换当前书签，折叠行标记首条。上下文清除筛选并定位。书签仅保留在当前数据中。
- v1.2 打开文件再点跟随，每 1.2 秒检查修改时间和长度，变化时重新加载。最多 32 MB、1600 万字符、15 万条。只读取已解码 TXT、CSV、TSV、LOG。高频写入时刷新速度受全文解析耗时影响。
- v1.3 深色主题、字号、重复折叠、窗口和列宽写入 CAT_Daily/LogDesk.settings。
