# SignPath Foundation 申请与配置步骤

这个仓库已经准备好了 SignPath Foundation 免费签名所需的文件；账号和项目申请需要由仓库所有者本人在 SignPath 完成。

## 已准备好的文件

- `LICENSE`：MIT License
- `CODE_SIGNING_POLICY.md`：代码签名策略（README 首页有链接）
- `.signpath/artifact-configuration.xml`：签名对象与元数据要求
- `.github/workflows/build-sign.yml`：GitHub Actions 构建、提交签名、验证、发布
- `AssemblyInfo.cs`：产品名 `FlClash SpeedTest`、版本 `1.0.0.0`

## 1. 申请 SignPath Foundation

1. 打开 <https://signpath.org/>，按 Apply 指引注册/登录 SignPath。
2. 创建并关联 GitHub 项目；安装 [SignPath GitHub App](https://github.com/apps/signpath)，授权访问 `aha-dlut/FlClashSpeedTest`。
3. 申请 SignPath Foundation 免费开源签名（提交仓库地址、License、发布说明）。
4. 等 SignPath 审核；通过后进入下一步。

> SignPath 会审核项目、维护状态和可信度；小型个人项目可能被拒绝或要求补充信息，免费签名不保证一定通过。  
> 如果申请页要求“项目已发布”，可以先创建 `v1.0.0` tag 或 Release；正式签名版等通过后再由 workflow 发布。

## 2. 配置 SignPath 项目

在 SignPath 中创建：

- Project slug：`flclash-speedtest`
- Signing policy slug：`release-signing`（生产签名，要求手动批准）
- Artifact configuration：把仓库里的 `.signpath/artifact-configuration.xml` 上传，并设为默认配置
- Organization ID：在 Organization → Settings 里复制

签名策略需要启用手动审批；每次签名请求由项目 Approver 批准。

## 3. 配置 GitHub 仓库变量和 Secret

进入仓库 **Settings → Secrets and variables → Actions**：

Variables：

| 名称 | 值 |
|---|---|
| `SIGNPATH_ORGANIZATION_ID` | SignPath 组织 ID |
| `SIGNPATH_PROJECT_SLUG` | `flclash-speedtest` |
| `SIGNPATH_SIGNING_POLICY_SLUG` | `release-signing` |

Secret：

| 名称 | 值 |
|---|---|
| `SIGNPATH_API_TOKEN` | SignPath 用户 API Token（该用户需有提交签名请求权限） |

没有配置 `SIGNPATH_PROJECT_SLUG` 时，workflow 只构建并上传未签名 artifact，不会提交签名，也不会创建 Release。

## 4. 触发签名发布

1. 确认 `AssemblyInfo.cs` 版本、workflow 里的 `parameters: version` 和 Artifact Configuration 的 `product-version` 一致（当前为 `1.0.0.0`）。
2. 创建并推送 tag：

```powershell
git tag v1.0.0
git push origin v1.0.0
```

3. 在 GitHub Actions 里查看 `Build and Sign`：
   - 构建；
   - 上传 unsigned artifact；
   - 提交 SignPath 签名请求；
   - 在 SignPath 里批准请求；
   - 下载/验证签名后的 exe；
   - 创建 GitHub Release 并附加签名版 exe。

4. 验证：

```powershell
Get-AuthenticodeSignature .\FlClashSpeedTest.exe
```

应显示 `Status: Valid`，发布者为 `SignPath Foundation`。

## 5. 之后发版

每次发布：

1. 更新 `AssemblyInfo.cs`、workflow 里的 version 和 tag；
2. 重新 tag 触发；
3. 在 SignPath 批准；
4. Release 会自动附加签名 exe。

## 注意

- 本仓库不再提交 `FlClashSpeedTest.exe`，避免用户下载未签名二进制；请从 GitHub Releases 下载签名版。
- SignPath 证书签给 SignPath Foundation，不签给个人；发布者显示为 SignPath Foundation。
- 首次签名发布后，SmartScreen 信誉需要积累，仍可能提示；不是签名后立即在所有电脑上消失。
- 本地开发仍可自行编译；未签名构建不要作为正式 Release 发布。
