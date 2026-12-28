# 发布 NuGet

仓库使用 **NuGet.org Trusted Publishing**（GitHub OIDC）发布，不保存长期 API key。
工作流：[`publish.yml`](workflows/publish.yml)。

## 一次性配置

### 1. 在 nuget.org 添加 Trusted Publishing 策略

登录 nuget.org → 右上角用户名 → **Trusted Publishing** → **Add a new policy**，填写：

| 字段 | 值 |
|---|---|
| Policy Name | `AwA.Bloub GitHub Release`（任意可读名称即可） |
| Package Owner | `AwAUI`（拥有 `AwAUI.*` 包前缀的组织；必须与包的 owner 一致） |
| CI/CD Provider | `GitHub Actions` |
| Repository Owner | `AwAUI` |
| Repository | `AwA.Bloub` |
| Workflow File | `publish.yml`（只写文件名，不要带 `.github/workflows/`） |
| Environment | 留空 |

工作流不使用 GitHub Environment，因此策略里的 **Environment** 必须留空。

### 2. 设置仓库变量

```sh
gh variable set NUGET_USER --repo AwAUI/AwA.Bloub --body "hejiale010426"
```

`NUGET_USER` 是 nuget.org 的**个人账号名（profile name）**，不是邮箱；即使 Package Owner 选择 `AwAUI` 组织，这里也必须填写创建该策略的个人账号，而不是组织名。
工作流运行时 `NuGet/login@v1.2.0` 会把 GitHub OIDC token 换成 1 小时有效的临时 API key；仓库里不需要、也不应该添加 `NUGET_API_KEY` secret。

## 发布

推荐通过 GitHub Release：

1. 打 tag，例如 `v0.1.0` 或 `v0.1.0-preview.1`；
2. 以该 tag 创建并发布 Release；
3. `Publish NuGet` 工作流会自动打包、推送到 nuget.org，并等待校验所有包进入 NuGet 索引。

也可以手动触发：

- Actions → **Publish NuGet** → **Run workflow**，填写 `version`；
- 勾选 `dry_run` 只打包并上传 artifact，不推送。

## 包清单

发布工作流从 `AwA.Bloub.slnx` 筛出所有 `src/` 库项目逐个打包（不构建 samples/tests）：

- `AwAUI.Bloub.Core`（`src/AwA.Bloub.Core/AwA.Bloub.Core.csproj`）
- `AwAUI.Bloub`（`src/AwA.Bloub/AwA.Bloub.csproj`）

## 本地验证

```sh
dotnet pack src/AwA.Bloub.Core/AwA.Bloub.Core.csproj -c Release -p:Version=0.1.0-test
dotnet pack src/AwA.Bloub/AwA.Bloub.csproj -c Release -p:Version=0.1.0-test
unzip -l artifacts/packages/AwAUI.Bloub.0.1.0-test.nupkg
```
