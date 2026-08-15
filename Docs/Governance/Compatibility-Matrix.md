# Compatibility Matrix

| Surface | Supported baseline | Verification |
|---|---|---|
| Unity Editor | Unity China `2022.3.62f3c1`, revision `1623fc0bbb97` | Pinned by `ProjectVersion.txt`; compiled by Unity EditMode and PlayMode verification |
| Shared C# language | C# `9.0` | Headless project and Unity asmdefs compile the same shared sources |
| Unity API profile | `.NET Standard 2.1` compatibility level | Project setting plus Unity compilation |
| Headless host | `.NET 8` target on SDK `9.0.301` | `global.json`, locked restore, Release test run |
| Windows Editor runtime | x64, Input System `1.7.0`, Addressables `1.21.21` | Full EditMode, PlayMode, Addressables and Golden verification |
| Framework package | `com.weave.platform` `0.1.0-preview.2`, gitlink `28a5583` | Recursive submodule checkout, package manifest and gitlink verification |
| Container | VContainer `1.17.0`, commit `177dbda557fd652ce7f5d1647a3621653e094373` | Unity package lock and bootstrap tests |
| Serialization | MessagePack `3.1.8`, Newtonsoft Json Unity package `3.2.1` | AOT codec fixtures, malformed payload tests and third-party hash verification |

IL2CPP player builds are not claimed by the current evidence. The release gate must remain incomplete until a supported target build runs on the release runner and its result is recorded in the Coverage Ledger.
