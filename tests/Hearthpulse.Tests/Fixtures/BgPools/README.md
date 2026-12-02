# Generated pool spot checks

`cards-258741.json` - fourteen Battlegrounds minions as HearthstoneJSON enUS build 258741 (patch 37.2, data of
2026-12-01) prints them, fields cut to what the check reads. `GeneratedPoolsTests` compares the generated pools
(`GhastcoilerPool.g.cs`, `UndeadPool.g.cs`, `PiratePool.g.cs`, `MinionPool.g.cs`) with them: cards whose stats changed
server-side after 37.0.0.255130 (Champion of Sargeras, The Last One Standing), Rot Hide Gnoll, two that the Ghastcoiler
and Undead pools both hold, cards new at 37.2 (Underrot Infestor, Crypt Crawler, Cut-rate Crewman) or back in the pool
(Manasaber, Thundering Abomination), the three Resilient pool minions (their mechanics lack RESILIENT), and Sacrificial
Wrathguard, which left the pool.

Made from the task snapshot of `tools/effects/fetch_bg_data.py` (2026-12-02, patch label 37.2.0.258741):

```
python3 -I -c "import json,sys; c={x['id']:x for x in json.load(open(sys.argv[1],encoding='utf-8'))}; keep=('id','dbfId','name','type','set','attack','health','techLevel','races','mechanics','text','isBattlegroundsPoolMinion','battlegroundsPremiumDbfId'); print(json.dumps([{k:c[i][k] for k in keep if k in c[i]} for i in sys.argv[2:]],indent=1,ensure_ascii=False))" <snapshot>/cards.enUS.json BG27_016 BG34_320 BG25_013 BG28_300 BG25_022 BG26_800 BG37_051 BG37_042 BG30_124 BG37_238 BG37_005 BG37_006 BG37_008 BG36_362
```

After a patch: regenerate the pools, then rebuild this file from the new snapshot with the same command (and the
ids the test names).
