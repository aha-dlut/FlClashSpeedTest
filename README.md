# FlClash SpeedTest

Windows 便携工具：对 FlClash 节点做真实下载测速，并直接切换节点。

## 下载

从 [GitHub Releases](https://github.com/aha-dlut/FlClashSpeedTest/releases) 下载 `FlClashSpeedTest.exe`。

当前未签名，SmartScreen 可能提示“未知发布者”：点“更多信息 → 仍要运行”。

## 功能

- 自动读取 FlClash 当前配置（节点、分组、端口、API 地址）
- 真实下载测速：MB/s、Mbps、首字节延迟
- 并发 1–10
- 关键词筛选、保存常用关键词
- 手动切换节点、测全部并切最快、断开旧连接
- 自动记住测速 URL、下载大小、并发数、测试组

## 使用

1. FlClash 开启外部控制器（默认 `127.0.0.1:9090`）
2. 双击 `FlClashSpeedTest.exe`
3. 点“连接 / 刷新”，选择测试组后测速或切换节点
4. 旧视频还走旧节点时，点“断开旧连接”

## 注意

- Windows 10 / 11，系统自带 .NET Framework 4.8
- 测速 URL 必须走当前测试组，默认 `https://proof.ovh.net/files/100Mb.dat`
- 并发会互相抢带宽；并发 1 最准
- 测速数据只流经内存，不写硬盘；会消耗机场流量
- 无托盘、无定时任务；关闭窗口即退出
- `settings.json` 可能包含 secret，不要发给别人
- 本工具与 FlClash 官方无关
