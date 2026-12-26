# 19 · command（开发只读命令）

> **硬性要求**：禁止保留旧方式；只保留最新稳定做法与对应代码/解释；本工具代码改动时，本文件同轮更新（并同步 `03-通用操作实现` 里对应条目）。

## 白名单前缀

sprites: / sigfields: / classfields: / fields: / classes: / sig: / wins / nectar / state / l1 / hand / feeder / foodcount / habread / hslots / dlcinfo / seatraw / variants / ui_settings / allbuttons / ancestors: / parent: / classparent: / inst: / meths: / enumdump: / quota / scores / beakdump / card_fields: / cardstd: / bonusstd: / info: / tr: / i2find / draftsummary / draftbonus / trayinfo / draftcard: / bannercheck / mainmenu / turn / now / carddump / cfgnow / cfgfmt / postclick: / gos: / children: / clickgo: / treedump:

## 用途
只用于排查/抓字段；正式对局不需要。不允许用它做正式操作（除调试）。
