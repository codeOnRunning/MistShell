---
name: mistshell-delivery-gate
description: MistShell 项目专用交付门禁。用户未明确确认验收完成前，禁止提交代码（git commit/push）和打包；验收完成后才允许打包并提交代码。直接使用 G:\tools\MistShell 仓库运行，发布包统一放到 G:\tools\mistShell.zip，文件名不带版本号，且不得包含连接、密钥等敏感数据。
---

# MistShell 交付门禁

本规则只适用于 `G:\tools\MistShell` 项目。

## 运行方式

- 直接使用本仓库：`G:\tools\MistShell`，不要把项目或发布包解压、复制到 `G:\tools` 下作为另一份工程。
- 开始菜单启动入口使用仓库根目录的 `run-mistshell.cmd`；它启动仓库内的构建产物，并使用仓库本地的 `data` 目录。
- `data` 是本机运行数据，不进入 Git，也绝不能进入发布包。

## 验收前（默认状态）

用户没有明确说出「验收完成」「验收通过」「可以提交」「可以打包」等确认前，视为验收未完成：

1. **禁止提交代码**：不要执行 `git commit`、`git push`，也不要创建提交或推送分支。
2. **禁止打包**：不要运行 `build.ps1`、`dotnet publish`、`Compress-Archive` 等生成发布包或 zip 的操作，也不要把包复制到共享目录。
3. 本地自检可以继续：`dotnet build`、单元测试、smoke tests、本地预览运行不属于“打包”，可以执行。
4. 不要自行判断验收完成；必须以用户当前对话中的明确确认作为依据。

## 验收完成后

用户明确确认验收完成后：

1. 先打包最新代码，发布包输出到 `G:\tools\mistShell.zip`。
2. 包名固定为 `mistShell.zip`，**不带版本号**，直接覆盖旧包。
3. 发布包只能包含程序文件、运行时和终端资源；**绝不能包含任何服务器连接、密码、私钥、公钥、主机指纹、日志、下载文件或 `data` 目录**。
4. 打包后必须检查压缩包：不得出现 `data/`、`connections.json`、`settings.json`、`downloads/`、`known_hosts`、`authorized_keys`、`*.key`、`*.pem`、`*.ppk`、`*.pub`、`*.p12`、`*.pfx`、`*.crt`、`*.cer`、`id_rsa*`、`*.log` 等敏感内容；确认无误后再复制到 `G:\tools\mistShell.zip`。
5. 确认打包成功、包内容完整后，再提交代码并按项目流程推送。

## Windows 启动入口

- 不要创建桌面快捷方式。
- 开始菜单快捷方式：`%APPDATA%\Microsoft\Windows\Start Menu\Programs\MistShell.lnk`，目标为仓库根目录的 `run-mistshell.cmd`，工作目录为 `G:\tools\MistShell`。
- 目标是让用户按 `Win` 键输入 `MistShell`（或 `mist`）即可用键盘启动仓库内的最新构建。

## 检查清单

- [ ] 用户已明确确认验收完成
- [ ] 最新代码已构建并通过测试
- [ ] `G:\tools\mistShell.zip` 已更新
- [ ] 包文件名不含版本号
- [ ] 包内不含 `data`、连接、密码、私钥、公钥、主机指纹、日志或下载文件
- [ ] 开始菜单快捷方式指向仓库根目录的 `run-mistshell.cmd`，桌面快捷方式不存在
- [ ] 代码提交完成
