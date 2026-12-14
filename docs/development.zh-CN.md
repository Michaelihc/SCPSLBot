# 构建与验证

[English](development.md) | 简体中文

```powershell
$env:SL_REFERENCES = 'C:\Program Files (x86)\Steam\steamapps\common\SCP Secret Laboratory Dedicated Server\SCPSL_Data\Managed'
dotnet build SCPSLBotAddon.sln -c Release -p:Platform=x64 -p:DeployToLocalServer=false
dotnet test SCPSLBot.PolicyTests\SCPSLBot.PolicyTests.csproj -c Release
node ..\.tests\lint-scenarios.js
```

构建说明：

- 设置 `SCPSL_METAREPO` 指向 metarepo 检出目录后，游戏引用、`ServerKeybinds`、`HsmAdapter` 和 `CustomItems` 都来自 metarepo 的共享构建属性（`docs/local-test-environment.md#build-dependencies`）。
  可用 `-p:ServerKeybindsProject=<path>`、`-p:HsmAdapterProject=<path>` 和 `-p:CustomItemsSource=<path>` 覆盖。
- `SL_REFERENCES` 或 `SCP_SL_MANAGED` 指向另一个游戏的 `Managed` 文件夹；默认为 Steam 专用服务器安装目录。
- 构建部署为可选启用。生产解决方案不包含服务器内测试和重载插件。

验证：

- 导航检查在一次性的离线主机槽位上，针对已打补丁的服务器资源运行，
  驱动程序会先验证资源补丁：
  - `python tests/playtest/tools/check_normal_round.py --scenario scpslbot-runtime-navmesh-gate --management`
  - `--scenario scpslbot-keycard-routing-survey --management`
  - `--scenario scpslbot-door-survey --management`

  见 [tests/playtest/README.md](../tests/playtest/README.md)（英文）。
- 专用的本地机器人测试部署使用端口 `8888`。用
  `tools\Start-BotTestServer8888.ps1` 启动。
