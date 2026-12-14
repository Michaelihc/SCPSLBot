# Build and verify

English | [简体中文](development.zh-CN.md)

```powershell
$env:SL_REFERENCES = 'C:\Program Files (x86)\Steam\steamapps\common\SCP Secret Laboratory Dedicated Server\SCPSL_Data\Managed'
dotnet build SCPSLBotAddon.sln -c Release -p:Platform=x64 -p:DeployToLocalServer=false
dotnet test SCPSLBot.PolicyTests\SCPSLBot.PolicyTests.csproj -c Release
node ..\.tests\lint-scenarios.js
```

Build notes:

- With `SCPSL_METAREPO` set to the metarepo checkout, game references, `ServerKeybinds`, `HsmAdapter` and `CustomItems` come from the metarepo's shared build props (`docs/local-test-environment.md#build-dependencies`).
  Override them with `-p:ServerKeybindsProject=<path>`, `-p:HsmAdapterProject=<path>` and `-p:CustomItemsSource=<path>`.
- `SL_REFERENCES` or `SCP_SL_MANAGED` points at another game `Managed` folder; the default is the Steam dedicated-server install.
- Build deployment is opt-in. The production solution excludes the in-server test and reload plugins.

Verification:

- The navigation gates run on a disposable offline-host slot against the patched server assets, and the
  driver verifies the asset patch first:
  - `python tests/playtest/tools/check_normal_round.py --scenario scpslbot-runtime-navmesh-gate --management`
  - `--scenario scpslbot-keycard-routing-survey --management`
  - `--scenario scpslbot-door-survey --management`

  See [tests/playtest/README.md](../tests/playtest/README.md).
- The dedicated local bot-testing deployment is port `8888`. Start it with
  `tools\Start-BotTestServer8888.ps1`.
