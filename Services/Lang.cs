using System.Collections.Generic;

namespace KiroSSH.Services
{
    // UI strings in English ("en") and Chinese ("cn").
    public static class Lang
    {
        private static string _current = "en";

        private static readonly Dictionary<string, (string En, string Cn)> T = new Dictionary<string, (string En, string Cn)>
        {
            // Common
            ["common.ok"] = ("OK", "确定"),
            ["common.cancel"] = ("Cancel", "取消"),
            ["common.browse"] = ("Browse...", "浏览..."),
            ["common.close"] = ("Close", "关闭"),

            // Toolbar
            ["tb.new"] = ("New", "新建"),
            ["tb.edit"] = ("Edit", "编辑"),
            ["tb.copy"] = ("Copy", "复制"),
            ["tb.delete"] = ("Delete", "删除"),
            ["tb.connect"] = ("Connect", "连接"),
            ["tb.sftp"] = ("SFTP", "SFTP"),
            ["tb.tunnels"] = ("Tunnels", "端口转发"),
            ["tb.cmdbar"] = ("Command Bar", "命令栏"),
            ["tb.settings"] = ("Settings", "设置"),
            ["tb.import"] = ("Import", "导入"),
            ["tb.export"] = ("Export", "导出"),
            ["tb.connect_tip"] = ("Connect the selected session (Enter)", "连接选中的会话 (Enter)"),
            ["tb.sftp_tip"] = ("Open SFTP for the current terminal tab, or for the selected session", "为当前终端标签或选中的会话打开 SFTP"),
            ["tb.cmdbar_tip"] = ("Show or hide the command bar (Ctrl+Shift+B)", "显示/隐藏命令栏 (Ctrl+Shift+B)"),

            // Sidebar
            ["sidebar.sessions"] = ("Sessions", "会话"),
            ["sidebar.filter"] = ("Search sessions...", "搜索会话..."),
            ["menu.connect"] = ("Connect", "连接"),
            ["menu.sftp"] = ("Open SFTP", "打开 SFTP"),
            ["menu.edit"] = ("Edit...", "编辑..."),
            ["menu.copy"] = ("Duplicate...", "复制会话..."),
            ["menu.delete"] = ("Delete", "删除"),

            // Status bar
            ["status.ready"] = ("Ready", "就绪"),
            ["status.connecting"] = ("Connecting to {0} ...", "正在连接 {0} ..."),
            ["status.connected"] = ("Connected: {0}", "已连接: {0}"),
            ["status.conn_failed"] = ("Connection failed: {0}", "连接失败: {0}"),
            ["status.disconnected"] = ("{0} disconnected", "{0} 已断开"),
            ["status.reconnecting"] = ("Reconnecting to {0} ...", "正在重新连接 {0} ..."),
            ["status.reconnecting_n"] = ("Reconnecting to {0} (attempt {1}) ...", "正在重新连接 {0} (第 {1} 次) ..."),
            ["status.reconnect_in"] = ("{0} disconnected. Reconnecting in {1} s ...", "{0} 已断开，{1} 秒后自动重连 ..."),
            ["status.reconnect_gave_up"] = ("Automatic reconnect to {0} gave up. Press Enter in the terminal to try again.", "自动重连 {0} 失败，已停止。在终端中按 Enter 可再次重连。"),
            ["status.sftp_opening"] = ("Opening SFTP to {0} ...", "正在打开 SFTP {0} ..."),
            ["status.sftp_connected"] = ("SFTP connected: {0}", "SFTP 已连接: {0}"),
            ["status.settings_applied"] = ("Settings applied", "设置已生效"),
            ["status.sent"] = ("Sent to {0} terminal(s)", "已发送到 {0} 个终端"),
            ["status.notfound"] = ("Not found: {0}", "未找到: {0}"),
            ["status.exported"] = ("Exported {0} sessions to {1} (passwords are not exported)", "已导出 {0} 个会话到 {1} (不含密码)"),
            ["status.imported"] = ("Imported {0} sessions", "已导入 {0} 个会话"),
            ["status.tunnel_errors"] = ("Some tunnels failed to start: {0}", "部分端口转发启动失败: {0}"),
            ["status.tunnels_started"] = ("{0} tunnel(s) started", "已启动 {0} 个端口转发"),
            ["status.logging"] = ("Logging to {0}", "日志写入 {0}"),

            // Messages
            ["msg.select_session"] = ("Select a session first.", "请先选择一个会话。"),
            ["msg.delete_session"] = ("Delete session \"{0}\"?", "删除会话 \"{0}\"？"),
            ["msg.sftp_disconnected"] = ("This SSH tab is disconnected. Reconnect it first (press Enter in the terminal).", "该 SSH 标签已断开，请先重连 (在终端中按 Enter)。"),
            ["msg.sftp_unavailable"] = ("The SFTP channel is not available on this server.", "该服务器的 SFTP 通道不可用。"),
            ["msg.no_active_ssh"] = ("Select a connected SSH tab first.", "请先选择一个已连接的 SSH 标签。"),
            ["msg.minimize_tray"] = ("Minimize to the system tray? Connections stay open.\n\nYes = minimize to tray\nNo = exit KiroSSH", "最小化到系统托盘？连接会保持。\n\n是 = 最小化到托盘\n否 = 退出 KiroSSH"),
            ["msg.key_missing"] = ("Private key file not found:\n{0}", "找不到私钥文件:\n{0}"),
            ["msg.key_error"] = ("Cannot read the private key:\n{0}", "无法读取私钥:\n{0}"),
            ["msg.conn_title"] = ("Connection", "连接"),
            ["msg.already_running"] = ("KiroSSH is already running.", "KiroSSH 已经在运行。"),

            // Host keys
            ["hk.title"] = ("Host Key Verification", "主机密钥验证"),
            ["hk.unknown"] = ("The server \"{0}\" presented a host key that is not known yet.\n\nKey type: {1}\nSHA256: {2}\nMD5: {3}\n\nTrust this host and continue?", "服务器 \"{0}\" 的主机密钥尚未记录。\n\n密钥类型: {1}\nSHA256: {2}\nMD5: {3}\n\n信任该主机并继续？"),
            ["hk.changed"] = ("WARNING: the host key of \"{0}\" has CHANGED.\nThis can mean someone is intercepting the connection.\n\nKey type: {1}\nSHA256: {2}\nMD5: {3}\n\nAccept the new key?", "警告: \"{0}\" 的主机密钥已改变。\n这可能意味着连接被拦截。\n\n密钥类型: {1}\nSHA256: {2}\nMD5: {3}\n\n接受新的密钥？"),

            // Tabs
            ["tab.reconnect"] = ("Reconnect", "重新连接"),
            ["tab.duplicate"] = ("Duplicate Session (Ctrl+Shift+D)", "复制会话 (Ctrl+Shift+D)"),
            ["tab.sftp"] = ("Open SFTP Here", "在此打开 SFTP"),
            ["tab.rename"] = ("Rename Tab...", "重命名标签..."),
            ["tab.rename_prompt"] = ("Tab name (leave empty to reset):", "标签名称 (留空恢复默认):"),
            ["tab.close"] = ("Close (Ctrl+Shift+W)", "关闭 (Ctrl+Shift+W)"),
            ["tab.close_others"] = ("Close Other Tabs", "关闭其他标签"),
            ["tab.close_right"] = ("Close Tabs to the Right", "关闭右侧标签"),
            ["tab.disconnected"] = ("(disconnected)", "(已断开)"),
            ["tab.close_tip"] = ("Close tab (middle-click also works)", "关闭标签 (也可鼠标中键)"),

            // Search bar
            ["search.find"] = ("Find:", "查找:"),
            ["search.next"] = ("Next ↓", "下一个 ↓"),
            ["search.prev"] = ("Previous ↑", "上一个 ↑"),

            // Command bar
            ["cmd.target_current"] = ("Current tab", "当前标签"),
            ["cmd.target_all"] = ("All terminals", "所有终端"),
            ["cmd.send"] = ("Send", "发送"),
            ["cmd.hint"] = ("Type a command, Enter to send, Up/Down for history", "输入命令，Enter 发送，上/下键查看历史"),

            // Terminal
            ["term.copy"] = ("Copy", "复制"),
            ["term.paste"] = ("Paste", "粘贴"),
            ["term.select_all"] = ("Select All", "全选"),
            ["term.clear_sel"] = ("Clear Selection", "取消选择"),
            ["term.clear_scrollback"] = ("Clear Scrollback", "清空滚动缓冲"),
            ["term.zoom_in"] = ("Larger Font (Ctrl+Wheel / Ctrl+=)", "放大字号 (Ctrl+滚轮 / Ctrl+=)"),
            ["term.zoom_out"] = ("Smaller Font (Ctrl+Wheel / Ctrl+-)", "缩小字号 (Ctrl+滚轮 / Ctrl+-)"),
            ["term.zoom_reset"] = ("Reset Font Size (Ctrl+0)", "恢复字号 (Ctrl+0)"),
            ["term.lost"] = ("Connection lost. Press Enter to reconnect.", "连接已断开，按 Enter 重新连接。"),

            // SFTP panel
            ["sftp.local"] = ("Local", "本地"),
            ["sftp.remote"] = ("Remote", "远程"),
            ["sftp.computer"] = ("This PC", "此电脑"),
            ["sftp.back"] = ("Back (Alt+Left)", "后退 (Alt+←)"),
            ["sftp.forward"] = ("Forward (Alt+Right)", "前进 (Alt+→)"),
            ["sftp.up"] = ("Parent folder (Backspace)", "上级目录 (Backspace)"),
            ["sftp.refresh"] = ("Refresh (F5)", "刷新 (F5)"),
            ["sftp.newfolder"] = ("New Folder", "新建文件夹"),
            ["sftp.rename"] = ("Rename (F2)", "重命名 (F2)"),
            ["sftp.delete"] = ("Delete (Del)", "删除 (Del)"),
            ["sftp.upload"] = ("Upload →", "上传 →"),
            ["sftp.download"] = ("← Download", "← 下载"),
            ["sftp.upload_tip"] = ("Upload the selected local items to the remote folder", "把选中的本地项目上传到远程目录"),
            ["sftp.download_tip"] = ("Download the selected remote items to the local folder", "把选中的远程项目下载到本地目录"),
            ["sftp.bookmarks"] = ("Bookmarks", "书签"),
            ["sftp.add_bookmark"] = ("Bookmark This Folder", "收藏当前目录"),
            ["sftp.remove_bookmark"] = ("Remove This Folder from Bookmarks", "从书签中移除当前目录"),
            ["sftp.no_bookmarks"] = ("(no bookmarks yet)", "(还没有书签)"),
            ["sftp.open"] = ("Open (Enter)", "打开 (Enter)"),
            ["sftp.edit"] = ("Edit Locally (changes upload on save)", "本地编辑 (保存后自动上传)"),
            ["sftp.copy_path"] = ("Copy Path", "复制路径"),
            ["sftp.show_explorer"] = ("Show in Explorer", "在资源管理器中显示"),
            ["sftp.col_name"] = ("Name", "名称"),
            ["sftp.col_size"] = ("Size", "大小"),
            ["sftp.col_modified"] = ("Modified", "修改时间"),
            ["sftp.cannot_open"] = ("Cannot open folder:\n{0}\n\n{1}", "无法打开目录:\n{0}\n\n{1}"),
            ["sftp.confirm_delete"] = ("Delete {0} item(s)?", "删除 {0} 个项目？"),
            ["sftp.confirm_delete_remote"] = ("Delete {0} remote item(s)? This cannot be undone.", "删除 {0} 个远程项目？此操作无法撤销。"),
            ["sftp.newfolder_prompt"] = ("Folder name:", "文件夹名称:"),
            ["sftp.rename_prompt"] = ("New name:", "新名称:"),
            ["sftp.select_local"] = ("Select local item(s) to upload.", "请先选择要上传的本地项目。"),
            ["sftp.select_remote"] = ("Select remote item(s) to download.", "请先选择要下载的远程项目。"),
            ["sftp.nothing"] = ("Nothing to transfer.", "没有需要传输的内容。"),
            ["sftp.uploading"] = ("Uploading", "正在上传"),
            ["sftp.downloading"] = ("Downloading", "正在下载"),
            ["sftp.edit_opening"] = ("Downloading {0} for editing ...", "正在下载 {0} 以便编辑 ..."),
            ["sftp.edit_watching"] = ("Editing {0}. Saved changes are uploaded automatically.", "正在编辑 {0}，保存后会自动上传。"),
            ["sftp.edit_uploaded"] = ("Uploaded {0} ({1})", "已上传 {0} ({1})"),
            ["sftp.edit_failed"] = ("Upload of {0} failed: {1}", "上传 {0} 失败: {1}"),
            ["sftp.transfer_done"] = ("{0}: {1} done, {2} skipped, {3} failed", "{0}: 完成 {1}，跳过 {2}，失败 {3}"),
            ["sftp.transfer_cancelled"] = ("{0} cancelled: {1} done before cancelling", "{0} 已取消: 取消前完成 {1} 个"),
            ["sftp.items"] = ("{0} items, {1} selected", "{0} 个项目，已选 {1} 个"),
            ["sftp.op_failed"] = ("Operation failed:\n{0}", "操作失败:\n{0}"),
            ["sftp.choose_local_folder"] = ("Open a local folder first (not \"This PC\").", "请先打开一个本地文件夹 (不能是 \"此电脑\")。"),
            ["sftp.exists_as_file"] = ("A file with this name already exists: {0}", "已存在同名文件: {0}"),
            ["sftp.recycle"] = ("Local items are moved to the Recycle Bin.", "本地项目会移到回收站。"),

            // Transfer window
            ["tw.preparing"] = ("Preparing file list ...", "正在准备文件列表 ..."),
            ["tw.queued"] = ("Waiting for the previous transfer to finish ...", "等待上一个传输完成 ..."),
            ["tw.file"] = ("File: {0}", "文件: {0}"),
            ["tw.overall"] = ("Overall: {0} / {1}", "总进度: {0} / {1}"),
            ["tw.cancel"] = ("Cancel", "取消"),
            ["tw.cancelling"] = ("Cancelling ...", "正在取消 ..."),

            // Conflict / error dialogs
            ["cf.title"] = ("File Already Exists", "文件已存在"),
            ["cf.msg"] = ("A file named \"{0}\" already exists in:\n{1}\n\nFolders with the same name are merged; this question is only about files.", "目标位置已存在名为 \"{0}\" 的文件:\n{1}\n\n同名文件夹会自动合并，这里只针对文件。"),
            ["cf.replace"] = ("Replace", "覆盖"),
            ["cf.skip"] = ("Skip", "跳过"),
            ["cf.rename"] = ("Keep Both", "保留两者"),
            ["cf.cancel"] = ("Cancel All", "全部取消"),
            ["cf.apply_all"] = ("Do this for all remaining files", "对后续所有同名文件执行此操作"),
            ["err.title"] = ("Transfer Error", "传输错误"),
            ["err.msg"] = ("Failed to transfer \"{0}\":\n\n{1}", "传输 \"{0}\" 失败:\n\n{1}"),
            ["err.retry"] = ("Retry", "重试"),
            ["err.skip"] = ("Skip", "跳过"),
            ["err.abort"] = ("Abort", "终止"),
            ["err.apply_all"] = ("Do this for all remaining errors", "对后续所有错误执行此操作"),

            // Session dialog
            ["sd.new"] = ("New Session", "新建会话"),
            ["sd.edit"] = ("Edit Session", "编辑会话"),
            ["sd.copy"] = ("Duplicate Session", "复制会话"),
            ["sd.general"] = ("General", "常规"),
            ["sd.advanced"] = ("Advanced", "高级"),
            ["sd.proxy"] = ("Proxy", "代理"),
            ["sd.name"] = ("Name", "名称"),
            ["sd.host"] = ("Host", "主机"),
            ["sd.port"] = ("Port", "端口"),
            ["sd.user"] = ("Username", "用户名"),
            ["sd.auth"] = ("Authentication", "认证方式"),
            ["sd.auth_password"] = ("Password", "密码"),
            ["sd.auth_key"] = ("Public key", "公钥"),
            ["sd.password"] = ("Password", "密码"),
            ["sd.password_hint"] = ("Leave empty to be asked when connecting", "留空则连接时询问"),
            ["sd.key"] = ("Private key", "私钥文件"),
            ["sd.passphrase"] = ("Key passphrase", "私钥口令"),
            ["sd.group"] = ("Group", "分组"),
            ["sd.timeout"] = ("Connect timeout (s)", "连接超时 (秒)"),
            ["sd.keepalive"] = ("Keep-alive interval (s)", "保活间隔 (秒)"),
            ["sd.startup"] = ("Run after login", "登录后执行"),
            ["sd.startup_hint"] = ("One command per line, for example: cd /var/log", "每行一条命令，例如: cd /var/log"),
            ["sd.autoreconnect"] = ("Reconnect automatically when the connection drops", "连接断开时自动重连"),
            ["sd.proxy_type"] = ("Proxy type", "代理类型"),
            ["sd.proxy_host"] = ("Proxy host", "代理主机"),
            ["sd.proxy_port"] = ("Proxy port", "代理端口"),
            ["sd.proxy_user"] = ("Proxy username", "代理用户名"),
            ["sd.proxy_pass"] = ("Proxy password", "代理密码"),
            ["sd.test"] = ("Test Connection", "测试连接"),
            ["sd.testing"] = ("Testing ...", "正在测试 ..."),
            ["sd.test_ok"] = ("Connection and login succeeded.\n\n{0}", "连接并登录成功。\n\n{0}"),
            ["sd.test_fail"] = ("Connection failed:\n\n{0}", "连接失败:\n\n{0}"),
            ["sd.host_required"] = ("Host is required.", "主机不能为空。"),
            ["sd.invalid_port"] = ("Port must be between 1 and 65535.", "端口必须在 1 到 65535 之间。"),
            ["sd.invalid_number"] = ("{0} must be a positive number.", "{0} 必须是正数。"),

            // Credential prompt
            ["pr.password_title"] = ("Password Required", "需要密码"),
            ["pr.password_msg"] = ("Password for {0}:", "{0} 的密码:"),
            ["pr.passphrase_title"] = ("Key Passphrase Required", "需要私钥口令"),
            ["pr.passphrase_msg"] = ("Passphrase for key {0}:", "私钥 {0} 的口令:"),
            ["pr.save"] = ("Save in this session (encrypted)", "保存到会话 (加密存储)"),

            // Settings dialog
            ["st.title"] = ("Settings", "设置"),
            ["st.font_family"] = ("Terminal font", "终端字体"),
            ["st.font_size"] = ("Font size", "字号"),
            ["st.fg"] = ("Text color", "文字颜色"),
            ["st.bg"] = ("Background color", "背景颜色"),
            ["st.cursor"] = ("Cursor color", "光标颜色"),
            ["st.scrollback"] = ("Scrollback lines", "滚动缓冲行数"),
            ["st.log"] = ("Save terminal output to log files", "把终端输出保存为日志文件"),
            ["st.logdir"] = ("Log folder", "日志目录"),
            ["st.logdir_hint"] = ("Empty = %APPDATA%\\KiroSSH\\logs", "留空 = %APPDATA%\\KiroSSH\\logs"),
            ["st.language"] = ("Language", "语言"),
            ["st.restore_tabs"] = ("Reopen last session's tabs on startup", "启动时重新打开上次的标签"),
            ["st.font_size_range"] = ("Font size must be between 6 and 72.", "字号必须在 6 到 72 之间。"),
            ["st.scrollback_min"] = ("Scrollback must be between 100 and 200000 lines.", "滚动缓冲必须在 100 到 200000 行之间。"),
            ["st.invalid_color"] = ("\"{0}\" is not a valid color. Use #RRGGBB.", "\"{0}\" 不是有效颜色，请使用 #RRGGBB。"),

            // Tunnel dialog
            ["tn.title"] = ("Port Forwarding - {0}", "端口转发 - {0}"),
            ["tn.type"] = ("Type", "类型"),
            ["tn.local_port"] = ("Local port", "本地端口"),
            ["tn.remote_host"] = ("Remote host", "远程主机"),
            ["tn.remote_port"] = ("Remote port", "远程端口"),
            ["tn.add"] = ("Add and Start", "添加并启动"),
            ["tn.start"] = ("Start", "启动"),
            ["tn.stop"] = ("Stop", "停止"),
            ["tn.remove"] = ("Remove", "删除"),
            ["tn.active"] = ("running", "运行中"),
            ["tn.stopped"] = ("stopped", "已停止"),
            ["tn.failed"] = ("failed: {0}", "失败: {0}"),
            ["tn.hint"] = ("Saved tunnels start automatically every time this session connects.", "保存的端口转发会在每次连接该会话时自动启动。"),
            ["tn.help_local"] = ("Local: 127.0.0.1:<local port> on this PC is forwarded to <remote host>:<remote port> as seen from the server.", "本地转发: 本机 127.0.0.1:<本地端口> 转发到服务器能访问的 <远程主机>:<远程端口>。"),
            ["tn.help_remote"] = ("Remote: <remote port> on the server is forwarded to 127.0.0.1:<local port> on this PC.", "远程转发: 服务器上的 <远程端口> 转发到本机 127.0.0.1:<本地端口>。"),
            ["tn.help_dynamic"] = ("Dynamic: a SOCKS5 proxy listens on 127.0.0.1:<local port> on this PC.", "动态转发: 本机 127.0.0.1:<本地端口> 提供 SOCKS5 代理。"),
            ["tn.invalid_port"] = ("Ports must be between 1 and 65535.", "端口必须在 1 到 65535 之间。"),
            ["tn.exists"] = ("This tunnel already exists.", "该端口转发已存在。"),

            // Tray
            ["tray.show"] = ("Show KiroSSH", "显示 KiroSSH"),
            ["tray.exit"] = ("Exit", "退出"),
            ["tray.minimized"] = ("KiroSSH is still running here. Connections stay open.", "KiroSSH 仍在后台运行，连接保持不变。"),
        };

        public static string Current
        {
            get { return _current; }
            set { _current = value == "cn" ? "cn" : "en"; }
        }

        public static bool HasKey(string key) => T.ContainsKey(key);

        public static IEnumerable<string> Keys => T.Keys;

        public static string Get(string key)
        {
            if (!T.TryGetValue(key, out var v)) return key;
            return _current == "cn" ? v.Cn : v.En;
        }

        public static string GetIn(string key, string language)
        {
            if (!T.TryGetValue(key, out var v)) return key;
            return language == "cn" ? v.Cn : v.En;
        }

        public static string F(string key, params object[] args) => string.Format(Get(key), args);
    }
}
