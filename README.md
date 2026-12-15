# CATStudio 增强组件

日常启动请用上一级工程目录的 CATStudio.exe 或 日志助手.exe。此仓库只保存增强组件、src 和配置快照，不含厂商运行库、抓包及个人收藏。请勿从这里直接运行 CATStudio.exe。

在工程根目录执行 `powershell.exe -NoProfile -File .\CAT-History\Switch-Version.ps1 v1.7.1`。可将版本换为 baseline、v1.0、v1.1、v1.2、v1.3、v1.3.1、v1.4、v1.5、v1.6、v1.7。退出程序后切换，每次备份被替换的组件至 CAT_Daily/Backups。切换不会覆盖现场配置或工作日志。baseline 早于结构整理，恢复原版的四个源码和两个旧组件。

在 CAT-History 中修改 CAT_Daily/Source 后运行 .\CAT_Daily\Build.ps1 编译并自检。提交时包括编译产物。版本切换读取已打标签的快照。工程根目录中的同名源码为部署副本。

- v1.0 共用 CAT-Tips.exe，原程序前台用 Ctrl+Shift+L，冲突时双击托盘图标。
- v1.1 搜索和屏蔽按正文匹配。Ctrl+B 切换当前书签，折叠行标记首条。上下文清除筛选并定位。书签仅保留在当前数据中。
- v1.2 打开文件再点跟随，每 1.2 秒检查修改时间和长度，变化时重新读取并复用未变行的分类结果。最多 32 MB、1600 万字符、15 万条。只读取已解码 TXT、CSV、TSV、LOG。高频写入时刷新速度受全文解析耗时影响。
- v1.3 深色主题、字号、重复折叠、窗口和列宽写入 CAT_Daily/LogDesk.settings。

- v1.3.1 根目录启动增强版后，托盘服务在运行期间注册全局 Ctrl+Shift+L，冲突时尝试 Ctrl+Alt+L，原快捷键恢复后自动切回。右键托盘可关闭本次全局快捷键。只启动日志助手.exe 不会启动托盘服务。支持先打开独立助手再启动增强版。使用 Switch-Version.ps1 v1.3.1 部署此补丁。

- v1.4 在 LogViewer 或 MiniViewer 显示所需页，按 Ctrl+Shift+L 打开助手，点击「导入当前页」或按 Ctrl+I。读取当前列表全部行（含滚动区以外），不切页、不使用剪贴板。等待结束前请勿翻页。再次点击可取消。成功后替换当前视图，取消或失败时保留原记录。多页历史请使用已导出的文本。版本切换脚本支持 v1.4。

- v1.5 将解析及筛选、文件读取、收藏和自检拆到 LogData.cs、LogInput.cs、AtFavorites.cs、SelfTest.cs。两个历史汉化 DLL 目录已原名移至工程 CAT_Daily/Backups，版本切换不动这些备份。
- v1.6 「复制结果」复制所有筛选记录的正文，包含已折叠的重复行。Ctrl+Shift+C 只复制选中正文，Ctrl+Shift+A 复制结果，Ctrl+S 导出当前结果。导出为带序号和时间的 UTF-8 文本，制表符和行内换行会转为空格。「视图」里可切换主题、调整字号和重置布局。

- v1.7 减少重复分类和表格重建。最小化或隐藏时暂停文件检查，恢复显示后自动跟进。搜索等待时间从 220 毫秒降至 130 毫秒。切换到其他应用后降低提示检测频率，快捷键独立响应。

- v1.7.1 可用工程根目录的 CATStudio.exe 或 Exec 下的 CATStudio 增强版.exe 启动。若原版已在运行，可再次打开增强入口补启托盘服务。直接打开 Exec/CATStudio.exe 只启动原版。增强入口由版本切换脚本从同一启动器复制，回滚旧版本时自动移入备份。
- 增强版托盘服务每约 2 秒检查 Windows 的窗口挂起状态，记录连接、无响应、恢复及监测结束到 CAT_Daily/AppHealth.log，超过 512 KiB 后只保留一个旧文件。观察时长从首次检测到无响应算起，短暂卡顿可能不会记录。只记进程指标与时间，不记录日志正文或设备数据。关闭提示进程即停止监测。

## 性能测试

在 CAT-History 运行 .\Tests\Performance.ps1。每轮用独立进程载入 3 万行合成日志，在屏幕外的窗口执行 8 次筛选切换、50 次定位滚动、5 次同条件刷新和一次追加后重新读取。计时不包含自动轮询间隔和搜索输入等待时间。managed 是加载前后托管堆的差值，不是总内存。不同电脑的结果会有差异。

## 开发与回归

增强组件只在 CAT-History/CAT_Daily/Source 维护。LogDesk.cs 负责界面和选择，LogData.cs 处理记录，LogInput.cs 和 Follow.cs 处理文件，Import.cs 读取当前页，Results.cs 负责复制与导出。配置和抓包仍由原厂目录管理。

在 CAT-History 运行 .\CAT_Daily\Build.ps1 后执行 .\Tests\Import.ps1。后者启动独立的 32 位模拟列表，检查 1000 条中文记录、筛选和取消；不读取实际抓包。提交前检查 git status，打新标签时同步更新 Switch-Version.ps1 和工程根目录的 CATStudio.bundle。
