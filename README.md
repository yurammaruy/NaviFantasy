<div align="center">

<img src="images/banner.jpg" alt="Navi Fantasy" width="100%">

<img src="images/icon.png" alt="" width="110">

# Navi Fantasy
### Hey! Sua fada companheira em Eorzea.

![FFXIV](https://img.shields.io/badge/FFXIV-Dalamud-2b6cff)

**[✨ Abra a página mágica: a fada segue o seu mouse, com música](https://yurammaruy.github.io/NaviFantasy/?lang=pt)**

**🇧🇷 Português** · [🇺🇸 English](docs/README.en.md) · [🇯🇵 日本語](docs/README.ja.md) · [🇩🇪 Deutsch](docs/README.de.md) · [🇫🇷 Français](docs/README.fr.md)

</div>

<p align="center"><img src="images/titles/pt_about.png" alt="Conheça a Navi" width="640"></p>

**Você olhava para o chefe e não viu o HP sumir? A roleta diária passou em branco? Três horas jogando sem um copo d'água?**

A Navi Fantasy é um plugin do Dalamud que coloca uma fada luminosa ao seu lado. Ela bate as asas, deixa um rastro de brilho, chama você pelo primeiro nome e avisa na hora certa, em frases curtas. Flutua perto do ombro sem tampar o personagem e desvia sozinha do mouse.

<p align="center"><img src="images/titles/pt_alerts.png" alt="Ela cuida de você" width="640"></p>

| | |
|:-:|---|
| ❤️ | **HP e mana**<br>Avisa quando caem abaixo do limite que você escolher e voa até os números na tela. |
| 🛡️ | **Em grupo**<br>Healer descobre quem precisa de cura; tank sabe quando os aliados apanham. |
| 📅 | **Rotina**<br>Lembra das roletas diárias pendentes e das cartas Moogle não lidas. |
| 💧 | **Saúde**<br>A cada 1h11 lembra você de comer e beber. Quando o personagem cai, deixa uma palavra gentil. |
| ✨ | **Você sabia?**<br>Uma curiosidade sobre o jogo a cada hora de descanso na cidade, entre 100 diferentes. |
| ⏱️ | **Seu ritmo**<br>Cada fala fica na tela de 3 a 10 segundos, como você preferir. |

<p align="center"><img src="images/titles/pt_boss.png" alt="Chefes sem susto" width="640"></p>

- Lê o que o inimigo está conjurando e dá uma dica curta para a sua função.
- Avisa áreas vermelhas, linhas, cones, dano no grupo, marcações e golpes que empurram.
- **Aprende cada chefe:** na próxima luta avisa alguns segundos antes e lembra o que machucou você.
- Cada parte pode ser ligada ou desligada. No PvP a fada fica desativada.

<p align="center"><img src="images/titles/pt_chocobo.png" alt="Chocobo vira fada" width="640"></p>

Ative em **Geral** e seu chocobo de batalha dá lugar à fada. Ela **voa em círculos** ao conjurar, **avança no inimigo** ao atacar e ganha uma **barra própria**, com os ícones de buffs logo abaixo. Em combate fala só o essencial: seu HP, o golpe do inimigo, o poder que ela vai usar e o HP dela. A troca acontece na sua tela.

<p align="center"><img src="images/titles/pt_style.png" alt="Do seu jeito" width="640"></p>

- **Nome:** batize sua fada. Em branco, ela é a Navi.
- **Cor:** barras RGB, código hexadecimal e um botão Padrão.
- **Tamanho:** ajuste como quiser.
- **Idiomas:** português, inglês, japonês, alemão e francês.

<p align="center"><img src="images/titles/pt_share.png" alt="Fadas compartilhadas" width="640"></p>

**Opcional.** Seus amigos podem ver a sua fada, e você a deles: cor, modo e movimentos. Falas e sons continuam só seus. A fada dos outros fica menor com a distância, e a aba **Arcadia** lista quem está por perto e o nome de cada fada.

**Precisa de:** Penumbra · Glamourer · PlayerSync ou Lightless Sync (o mesmo para os dois) · Navi Fantasy

1. Na aba **Fada**, clique em **Gerar mod para o Penumbra** e confirme a pasta de mods.
2. No Penumbra, ative **NaviFantasy Aparencia** e digite `/penumbra redraw self`.
3. Marque **Ativar** para ver as fadas dos amigos pareados.
4. Mudou a cor ou o modo? Clique em **Aplicar mudança**. Algo estranho? Use o **Tutorial** ou o **Diagnóstico**.

<p align="center"><img src="images/titles/pt_install.png" alt="Instale em 1 minuto" width="640"></p>

1. No jogo, digite `/xlsettings` e abra a aba **Experimental**.
2. Em **Custom Plugin Repositories**, cole o link, clique em **+** e salve.
3. Digite `/xlplugins`, procure **Navi Fantasy** e clique em **Install**.

```
https://github.com/yurammaruy/NaviFantasy/releases/download/latest/repo.json
```

<p align="center"><img src="images/titles/pt_cmd.png" alt="Comandos" width="640"></p>

| | |
|---|---|
| `/navi` | abre as configurações |
| `/navi status` | mostra o que ela detectou |
| `/navi test <tipo>` | toca um aviso de exemplo |
| `/navi roulettes` | mostra as roletas do dia |
| `/navi mail` | mostra o que o detector de cartas vê |
| `/navi boss` | trata toda luta como luta de chefe |
| `/navi record` | grava os ataques inimigos |
| `/ykff14` | conta uma curiosidade |

💙 **Feita com carinho** para ajudar jogadores com autismo e TDAH: lembretes gentis para o que é fácil esquecer. E uma carta de amor a uma certa fada irritante e muito útil.

Para desenvolvedores: SDK do .NET 10, `dotnet build -c Release`.

---

<sub>Projeto de fã não oficial, sem afiliação com a Nintendo ou a Square Enix. Plugins de terceiros não são suportados pela Square Enix; use por sua conta e risco.</sub>
