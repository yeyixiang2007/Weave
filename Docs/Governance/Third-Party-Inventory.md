# Third-Party Inventory

| Dependency | Version or revision | License evidence | Integrity evidence |
|---|---|---|---|
| MessagePack for C# | `2.5.198` | `Packages/com.weave.platform/Runtime/ThirdParty/MessagePack/LICENSE.md` | Vendored DLL hashes in `Third-Party-Inventory.json` |
| CsvHelper | `30.0.1`, repository commit `7634db3aff3481ebded76e1226584aaffa9b25a0` | NuGet license expression `MS-PL OR Apache-2.0` | Vendored DLL hash in `Third-Party-Inventory.json` |
| RTLTMPro runtime | commit `f480419bbbffed1be3c129d68cc0182afcfbcac3` | Vendored `LICENSE.txt` and `DEPENDENCIES.md` | Source revision is pinned in `DEPENDENCIES.md` |
| Noto Sans fonts | Noto hinted static distribution | `Assets/Product/Resources/Fonts/Noto-LICENSE.txt` | Font hashes in `Third-Party-Inventory.json` |
| VContainer | `1.17.0`, commit `177dbda557fd652ce7f5d1647a3621653e094373` | Upstream package license | Unity package lock commit hash |

`Tools/Verify-RepositoryBaseline.ps1` verifies every vendored binary and font hash. Registry and Git package resolution remains governed by `Packages/packages-lock.json`.
