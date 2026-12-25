<div align="center">

<img src="../images/banner.jpg" alt="Navi Fantasy" width="100%">

<img src="../images/icon.png" alt="" width="110">

# Navi Fantasy
### Hey! エオルゼアで寄り添う妖精の相棒。

![FFXIV](https://img.shields.io/badge/FFXIV-Dalamud-2b6cff)

**[✨ 魔法のページを開く：妖精がマウスを追いかけます（音楽付き）](https://yurammaruy.github.io/NaviFantasy/?lang=ja)**

[🇧🇷 Português](../README.md) · [🇺🇸 English](README.en.md) · **🇯🇵 日本語** · [🇩🇪 Deutsch](README.de.md) · [🇫🇷 Français](README.fr.md)

</div>

<p align="center"><img src="../images/titles/ja_about.png" alt="ナビの紹介" width="640"></p>

**ボスに集中してHPを見逃した？ ルーレットのボーナスを忘れた？ 3時間、水も飲まずにプレイ？**

Navi Fantasyは、光る妖精をそばに呼ぶDalamudプラグインです。羽ばたきながらきらめきを残し、あなたをファーストネームで呼び、必要なときに短い言葉で知らせます。肩の近くに浮かび、キャラクターを隠さず、マウスをよけます。

<p align="center"><img src="../images/titles/ja_alerts.png" alt="あなたを見守る" width="640"></p>

| | |
|:-:|---|
| ❤️ | **HPとMP**<br>設定した値を下回ると知らせ、画面の数値まで飛んでいきます。 |
| 🛡️ | **パーティ**<br>ヒーラーは回復が必要な人を、タンクは味方の被弾を把握できます。 |
| 📅 | **日課**<br>未消化のルーレットと未読のモーグリレターを知らせます。 |
| 💧 | **体調**<br>1時間11分ごとに飲食を思い出させます。戦闘不能のときは優しい一言を。 |
| ✨ | **豆知識**<br>街で1時間休むごとに、100種類の豆知識を一つ。 |
| ⏱️ | **表示時間**<br>セリフは3〜10秒の間で調整できます。 |

<p align="center"><img src="../images/titles/ja_boss.png" alt="ボス戦も安心" width="640"></p>

- 敵の詠唱を読み取り、ロールに合わせた短いヒントを出します。
- 範囲、直線、扇形、全体攻撃、マーカー、ノックバックを警告します。
- **ボスを学習：**次の戦闘では数秒早く知らせ、痛かった攻撃も教えます。
- 各機能は個別にオン・オフできます。PvPでは無効です。

<p align="center"><img src="../images/titles/ja_chocobo.png" alt="チョコボが妖精に" width="640"></p>

**一般**タブで有効にすると、バディチョコボの代わりに妖精が登場します。詠唱中は**円を描いて飛び**、攻撃では**敵に突進**し、**専用のバー**（下にバフアイコン）が付きます。戦闘中は大事なことだけを話します。変化はあなたの画面上のものです。

<p align="center"><img src="../images/titles/ja_style.png" alt="自分好みに" width="640"></p>

- **名前：**自由に命名。空欄ならNavi。
- **色：**RGBスライダー、16進コード、標準ボタン。
- **サイズ：**お好みで調整。
- **言語：**ポルトガル語、英語、日本語、ドイツ語、フランス語。

<p align="center"><img src="../images/titles/ja_share.png" alt="妖精をシェア" width="640"></p>

**任意機能。**フレンドとお互いの妖精（色、モード、動き）が見えます。セリフと音はあなただけのもの。他の人の妖精は距離に応じて小さく表示され、**Arcadia**タブで近くの人と妖精の名前を確認できます。

**必要なもの：**Penumbra · Glamourer · PlayerSync または Lightless Sync（二人とも同じもの）· Navi Fantasy

1. **妖精**タブで「Penumbra用のModを作成」を押し、Modフォルダーを確定します。
2. Penumbraで **NaviFantasy Aparencia** を有効にし、`/penumbra redraw self` と入力します。
3. 「有効化」にチェックすると、ペアのフレンドの妖精が見えます。
4. 色やモードを変えたら「変更を適用」。困ったときはチュートリアルや診断を。

<p align="center"><img src="../images/titles/ja_install.png" alt="1分で導入" width="640"></p>

1. ゲーム内で `/xlsettings` を入力し、**Experimental** タブを開きます。
2. **Custom Plugin Repositories** にリンクを貼り、**+** を押して保存します。
3. `/xlplugins` で **Navi Fantasy** を検索し、**Install** を押します。

```
https://github.com/yurammaruy/NaviFantasy/releases/download/latest/repo.json
```

<p align="center"><img src="../images/titles/ja_cmd.png" alt="コマンド" width="640"></p>

| | |
|---|---|
| `/navi` | 設定を開く |
| `/navi status` | 検出内容を表示 |
| `/navi test <種類>` | 通知のサンプル |
| `/navi roulettes` | 今日のルーレット |
| `/navi mail` | 手紙検出の状態 |
| `/navi boss` | 全戦闘をボス戦扱い |
| `/navi record` | 敵の攻撃を記録 |
| `/ykff14` | 豆知識を一つ |

💙 **心を込めて。**自閉症やADHDのあるプレイヤーが忘れがちなことを優しく思い出せるように作りました。ちょっとうるさくて、とても頼れるあの妖精へのラブレターでもあります。

開発者向け：.NET 10 SDK、`dotnet build -c Release`。

---

<sub>非公式のファンプロジェクトです。任天堂およびスクウェア・エニックスとは関係ありません。サードパーティ製プラグインはサポート対象外です。自己責任でご利用ください。</sub>
