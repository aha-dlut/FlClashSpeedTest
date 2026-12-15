# FlClash SpeedTest

一个 Windows 便携小工具：给 FlClash 节点做**真实下载测速**，并直接切换节点。

> 当前为回滚后的简单版：手动测速/切换，不含托盘和定时任务。

FlClash 自带的“测速”只看延迟，看不出哪个节点下载快。这个工具会通过本地代理实际下载数据，按 MB/s 排序，并支持并发测试和关键词筛选。

## 功能

- 自动读取 FlClash 当前配置（节点、分组、端口、API 密钥）
- 真实下载测速：显示 MB/s、Mbps、首字节延迟
- 并发测速（1–10，默认 3）
- 双击/按钮直接切换 FlClash 节点
- 测全部并切换到最快节点
- 关键词筛选：如输入 `日本` 只测日本节点；`JP` 不区分大小写
- 保存常用筛选关键词到下拉列表
- 断开旧连接，让新连接立即使用新节点
- 自动记住测速 URL、下载大小、并发数、测试组和筛选关键词

## 使用要求

- Windows 10 / 11（需要系统自带的 .NET Framework 4.8）
- FlClash 正在运行，并开启**外部控制器**（设置 → 网络/高级 → 外部控制器，默认 `127.0.0.1:9090`）
- 如果设置了 secret，填到界面“密钥”里

## 下载

从 [GitHub Releases](https://github.com/aha-dlut/FlClashSpeedTest/releases) 下载签名版 `FlClashSpeedTest.exe`。

## Beta / 未签名版本

当前仓库尚未完成 SignPath Foundation 审核，Release 签名流程已准备好但可能还没有已签名版本。  
如果暂时没有 Release，可在本地从源码构建（未签名，SmartScreen 可能提示）。

## 快速开始

1. 双击 `FlClashSpeedTest.exe`
2. 点“连接 / 刷新”
3. “测试组”选择 `🚀节点选择` 这类手动组
4. 测速：
   - “测试全部”：测当前筛选出的所有节点
   - “测试所选”：只测表格里选中的节点
   - “测全部并切最快”：测完自动切到最快的节点
5. 手动切换：选中行后点“切换到所选”，或直接双击该行
6. 切换后如果旧视频/下载还占着旧节点，点“断开旧连接”

## 筛选

| 操作 | 说明 |
|---|---|
| 筛选框输入 `日本` | 表格只显示名字含“日本”的节点 |
| 输入 `JP` | 不区分大小写，匹配含“JP”的节点名 |
| `保存当前` | 把当前关键词保存到“已存”下拉列表 |
| 已存下拉 | 选择后立即筛选 |
| `删除` | 删除选中的已保存关键词 |
| `清空` | 清空筛选框，显示全部节点 |

筛选后，“测试全部”和“测全部并切最快”都只作用于当前显示出来的节点。

## 设置

`settings.json`（exe 同目录，首次运行生成）会保存：

- 测速 URL、下载 MB、并发数
- 测试组、API 地址、secret、mixed-port
- 已保存的筛选关键词

修改后离开输入框或关闭窗口会自动保存；下次打开自动恢复。  
`settings.json` 可能包含 secret，不要提交到 Git 或发给别人。

## 注意事项

- **测速 URL 必须走测试组**。如果规则把测试 URL 分流到直连或其他组，结果不准。默认地址为 `https://proof.ovh.net/files/100Mb.dat`。
- **并发会互相抢带宽**：并发 1 最准，3–10 更快但速度仅供排序参考。
- **自动组不能当测试组**：`♻️自动选择`、`🇯🇵日本节点` 是 URLTest 自动组；它们会显示在表格里，但“测试全部”只测具体落地节点。双击自动组可以切回自动选节点。
- **换机场后**：工具会自动找主出口组；默认测速地址一般走 `MATCH → 漏网之鱼 → 主组`，可避免新机场把 Google 测速地址直连的问题。
- **FlClash 界面图标可能不刷新**：工具通过外部 API 改内核选择，FlClash 界面可能仍高亮旧卡片；实际流量和工具状态为准。切页或重启 FlClash 通常可同步。
- **旧连接不会自动断开**：切换节点只影响新连接；视频/下载需点“断开旧连接”或重开。
- 测速下载的数据只在内存中，不落盘；只消耗机场流量。

## Code signing policy

Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org).

- Signing is done through GitHub Actions from this repository's source.
- Artifact configuration: `.signpath/artifact-configuration.xml`
- Workflow: `.github/workflows/build-sign.yml`
- Full policy: [CODE_SIGNING_POLICY.md](CODE_SIGNING_POLICY.md)
- Setup steps: [docs/SIGNPATH_SETUP.md](docs/SIGNPATH_SETUP.md)

Status: SignPath Foundation application/configuration is pending. Until the project is accepted, published builds may still be unsigned and SmartScreen may warn.

## 从源码构建

需要 Windows 自带的 .NET Framework 编译器：

```powershell
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe `
  /target:winexe /out:FlClashSpeedTest.exe `
  /win32icon:app.ico /win32manifest:app.manifest `
  /r:System.dll /r:System.Core.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll `
  /r:System.Data.dll /r:System.Net.Http.dll /r:System.Web.Extensions.dll /r:System.Xml.dll `
  FlClashSpeedTest.cs AssemblyInfo.cs
```

本地构建不包含签名；正式签名版由 GitHub Actions 构建并提交 SignPath 签名。

## 说明

- 读取 FlClash 的 API 地址和 secret 只保存在本地 `settings.json`，不会上传。
- 工具与 FlClash 官方无关。
- 测速结果受节点、地区、晚高峰影响；测速文件下载快不代表视频 CDN 快，可以把测速 URL 换成视频 CDN 大文件。

## License

[MIT](LICENSE)
