# Third-party notices

This source tree includes the [LocalExile license](LICENSE). The PoE2 server incorporates
[@sealils's work](https://github.com/sealils/LocalExile2/tree/49d4914c4825b6070fb9654db6052d138ce8591e)
and adapts the 1.0 protocol, schema and data tools from
[@overabstractor's fork](https://github.com/overabstractor/LocalExile2/tree/c70a7e49c576598fd641d34f2182122f5e1f7e7f).
The following components are used when building, running or generating local data.

| Component | Used for | License |
|---|---|---|
| [LocalExile](https://github.com/LocalExile/LocalExile) | the project this one was forked from | GPL-2.0 |
| .NET runtime | runs the servers and tools | MIT |
| Microsoft.Data.Sqlite, SQLitePCLRaw | the save database | MIT, Apache-2.0 |
| SQLite | the save database | public domain |
| Node.js | runs ooz-wasm | MIT and others |
| ooz-wasm | decompresses the game's bundles, as a separate program | GPL-3.0-or-later |
| Python | runs the data generators | PSF-2.0 |
| [dat-schema](https://github.com/poe-tool-dev/dat-schema) | the columns of the game's tables (`data/schema`) | MIT |

This project is unaffiliated with Grinding Gear Games. Local data generation reads the player's own installed copy.
Keep generated data, account files and keys private.
