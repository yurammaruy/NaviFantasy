using System.Collections.Generic;
using System.Globalization;

namespace NaviFantasy;

public enum NaviLanguage
{
    Portuguese = 0,
    English = 1,
    Japanese = 2,
    German = 3,
    French = 4,
}

/// <summary>All the texts of the plugin, in the 4 game languages plus Brazilian Portuguese. Order: pt, en, ja, de, fr.</summary>
public static class Loc
{
    public static NaviLanguage Current { get; set; } = NaviLanguage.Portuguese;

    public static readonly NaviLanguage[] All =
    {
        NaviLanguage.Portuguese, NaviLanguage.English, NaviLanguage.Japanese, NaviLanguage.German, NaviLanguage.French,
    };

    public static string NativeName(NaviLanguage language) => language switch
    {
        NaviLanguage.Portuguese => "Português (BR)",
        NaviLanguage.English => "English",
        NaviLanguage.Japanese => "日本語",
        NaviLanguage.German => "Deutsch",
        NaviLanguage.French => "Français",
        _ => "English",
    };

    public static string Code(NaviLanguage language) => language switch
    {
        NaviLanguage.Portuguese => "pt",
        NaviLanguage.English => "en",
        NaviLanguage.Japanese => "ja",
        NaviLanguage.German => "de",
        NaviLanguage.French => "fr",
        _ => "en",
    };

    public static bool Has(string key) => Table.ContainsKey(key);

    public static string Get(string key, params object[] args)
    {
        if (!Table.TryGetValue(key, out var forms))
            return key;

        var text = forms[(int)Current];
        if (string.IsNullOrEmpty(text))
            text = forms[(int)NaviLanguage.English];

        return args.Length == 0 ? text : string.Format(CultureInfo.InvariantCulture, text, args);
    }

    private static readonly Dictionary<string, string[]> Table = new()
    {
        // ------------------------------------------------------------------ fairy messages
        ["hp_low"] = new[]
        {
            "{0}, seu HP está baixo!",
            "{0}, your HP is low!",
            "{0}、HPが低いよ！",
            "{0}, deine LP sind niedrig!",
            "{0}, tes PV sont bas !",
        },
        ["mp_low"] = new[]
        {
            "{0}, sua mana está baixa!",
            "{0}, your MP is low!",
            "{0}、MPが少ないよ！",
            "{0}, deine MP sind niedrig!",
            "{0}, tes PM sont bas !",
        },
        ["ally_heal"] = new[]
        {
            "{0} precisa de cura!",
            "{0} needs healing!",
            "{0}に回復が必要だよ！",
            "{0} braucht Heilung!",
            "{0} a besoin de soins !",
        },
        ["allies_hurt"] = new[]
        {
            "{0}, seus aliados estão sofrendo dano!",
            "{0}, your allies are taking damage!",
            "{0}、仲間がダメージを受けているよ！",
            "{0}, deine Verbündeten erleiden Schaden!",
            "{0}, tes alliés subissent des dégâts !",
        },
        ["boss_cast"] = new[]
        {
            "{0} está preparando {1}!",
            "{0} is preparing {1}!",
            "{0}が{1}を準備しているよ！",
            "{0} bereitet {1} vor!",
            "{0} prépare {1} !",
        },
        ["strong_attack"] = new[]
        {
            "um golpe forte",
            "a powerful attack",
            "強力な攻撃",
            "einen starken Angriff",
            "une attaque puissante",
        },
        ["daily"] = new[]
        {
            "{0}, você ainda tem atividades diárias: {1}!",
            "{0}, you still have daily activities to do: {1}!",
            "{0}、まだ今日のデイリーが残ってるよ：{1}！",
            "{0}, du hast noch tägliche Aufgaben: {1}!",
            "{0}, il te reste des activités quotidiennes : {1} !",
        },
        ["and_more"] = new[]
        {
            " e mais {0}",
            " and {0} more",
            " 他{0}件",
            " und {0} weitere",
            " et {0} autres",
        },
        ["mail"] = new[]
        {
            "{0}, você tem cartas no correio que ainda não leu!",
            "{0}, you have unread letters in your mailbox!",
            "{0}、未読の手紙が届いているよ！",
            "{0}, du hast ungelesene Briefe im Briefkasten!",
            "{0}, tu as des lettres non lues dans ta boîte aux lettres !",
        },
        ["hydration"] = new[]
        {
            "Seu personagem não precisa comer nem beber mas você sim, não queremos perder nenhum jogador dedicado.",
            "Your character doesn't need to eat or drink, but you do. We don't want to lose a single dedicated player.",
            "キャラクターは食べなくても飲まなくても平気だけど、あなたはそうじゃないよ。熱心なプレイヤーを失いたくないからね。",
            "Dein Charakter muss weder essen noch trinken, aber du schon. Wir wollen keinen engagierten Spieler verlieren.",
            "Ton personnage n'a besoin ni de manger ni de boire, mais toi, si. Nous ne voulons perdre aucun joueur dévoué.",
        },
        ["fact_prefix"] = new[]
        {
            "Você sabia?",
            "Did you know?",
            "知ってた？",
            "Wusstest du schon?",
            "Le saviez-vous ?",
        },

        // ------------------------------------------------------------------ settings window
        ["cfg_chocobo"] = new[]
        {
            "Transformar o chocobo companheiro na Navi",
            "Turn your chocobo companion into Navi",
            "バディチョコボをナビィに変える",
            "Chocobo-Gefährten in Navi verwandeln",
            "Transformer le chocobo compagnon en Navi",
        },
        ["cfg_chocobo_note"] = new[]
        {
            "Só muda o que você vê. Com o chocobo invocado, ela fica no lugar dele e não voa até a HUD. Afeta somente o seu chocobo companheiro e o de quem usa este mod. Nenhum outro chocobo é alterado.",
            "Only changes what you see. While the chocobo is out, she takes its place and does not fly to the HUD. It only affects your chocobo companion and those of players who use this mod. No other chocobo is changed.",
            "見た目が変わるのは自分の画面だけです。チョコボを呼んでいる間はその場所にいて、HUDへは飛びません。影響するのは自分のバディチョコボと、このModを使うプレイヤーのものだけです。他のチョコボは変更されません。",
            "Ändert nur deine Ansicht. Solange der Chocobo da ist, nimmt sie seinen Platz ein und fliegt nicht zum HUD. Betrifft nur deinen Begleitchocobo und die von Spielern mit diesem Mod. Kein anderer Chocobo wird verändert.",
            "Visible seulement par vous. Tant que le chocobo est là, elle prend sa place et ne vole pas vers l'interface. N'affecte que votre chocobo compagnon et ceux des joueurs qui utilisent ce mod. Aucun autre chocobo n'est modifié.",
        },
        ["cfg_color"] = new[]
        {
            "Cor da fada",
            "Fairy color",
            "妖精の色",
            "Farbe der Fee",
            "Couleur de la fée",
        },
        ["cfg_default"] = new[]
        {
            "Padrão",
            "Default",
            "元に戻す",
            "Standard",
            "Par défaut",
        },
        ["tab_name"] = new[]
        {
            "Fada",
            "Fairy",
            "妖精",
            "Fee",
            "Fée",
        },
        ["cfg_name"] = new[]
        {
            "Nome da fada",
            "Fairy name",
            "妖精の名前",
            "Name der Fee",
            "Nom de la fée",
        },
        ["cfg_name_note"] = new[]
        {
            "Em branco, ela se chama Navi.",
            "Leave it blank and she is called Navi.",
            "空欄なら名前はナビィになります。",
            "Leer gelassen heißt sie Navi.",
            "Laissé vide, elle s'appelle Navi.",
        },
        ["combat_hp"] = new[]
        {
            "Seu HP está baixo, cuidado.",
            "Your HP is low, be careful.",
            "HPが低いよ、気をつけて。",
            "Deine LP sind niedrig, pass auf.",
            "Tes PV sont bas, attention.",
        },
        ["combat_enemy"] = new[]
        {
            "Cuidado, ele vai usar {0}!",
            "Watch out, it is going to use {0}!",
            "気をつけて、敵が{0}を使うよ！",
            "Vorsicht, gleich kommt {0}!",
            "Attention, il va utiliser {0} !",
        },
        ["combat_mine"] = new[]
        {
            "Eu vou usar o meu {0}!",
            "I am going to use my {0}!",
            "わたしの{0}を使うよ！",
            "Ich setze mein {0} ein!",
            "Je vais utiliser mon {0} !",
        },
        ["combat_my_hp"] = new[]
        {
            "Meu HP está baixo.",
            "My HP is low.",
            "わたしのHPが低いよ。",
            "Meine LP sind niedrig.",
            "Mes PV sont bas.",
        },
        ["pen_enable"] = new[]
        {
            "Ativar: ver as fadas de outros jogadores",
            "Enable: see other players' fairies",
            "有効化：他のプレイヤーの妖精を表示",
            "Aktivieren: Feen anderer Spieler sehen",
            "Activer : voir les fées des autres joueurs",
        },
        ["pen_create"] = new[]
        {
            "Gerar mod para o Penumbra",
            "Create Penumbra mod",
            "Penumbra用のModを作成",
            "Penumbra-Mod erstellen",
            "Créer le mod Penumbra",
        },
        ["pen_howto"] = new[]
        {
            "Escolha a pasta principal de mods do Penumbra. O mod é criado lá dentro.",
            "Choose Penumbra's main mod folder. The mod is created inside it.",
            "Penumbraのメインのmodフォルダーを選んでください。その中にModが作成されます。",
            "Wähle den Hauptordner der Penumbra-Mods. Der Mod wird darin erstellt.",
            "Choisissez le dossier principal des mods de Penumbra. Le mod y est créé.",
        },
        ["pen_path"] = new[]
        {
            "Caminho da pasta do mod",
            "Mod folder path",
            "Modフォルダーの場所",
            "Pfad des Mod-Ordners",
            "Chemin du dossier du mod",
        },
        ["pen_apply"] = new[]
        {
            "Aplicar mudança",
            "Apply change",
            "変更を適用",
            "Änderung anwenden",
            "Appliquer le changement",
        },
        ["pen_created"] = new[]
        {
            "Criado em: {0}",
            "Created at: {0}",
            "作成しました：{0}",
            "Erstellt unter: {0}",
            "Créé ici : {0}",
        },
        ["pen_applied"] = new[]
        {
            "Mudança aplicada.",
            "Change applied.",
            "変更を適用しました。",
            "Änderung angewendet.",
            "Changement appliqué.",
        },
        ["pen_nopenumbra"] = new[]
        {
            "O Penumbra não respondeu. Ele está instalado e ativo?",
            "Penumbra did not answer. Is it installed and enabled?",
            "Penumbraが応答しません。導入されていて有効ですか？",
            "Penumbra antwortet nicht. Ist es installiert und aktiv?",
            "Penumbra ne répond pas. Est-il installé et activé ?",
        },
        ["pen_nofile"] = new[]
        {
            "Não achei no personagem um arquivo livre de outros mods.",
            "No file free of other mods was found on your character.",
            "他のModが使っていないファイルが見つかりません。",
            "Keine Datei ohne andere Mods am Charakter gefunden.",
            "Aucun fichier libre d'autres mods sur votre personnage.",
        },
        ["pen_badpath"] = new[]
        {
            "Esse caminho não é a pasta do mod NaviFantasy Aparencia.",
            "That path is not the NaviFantasy Aparencia mod folder.",
            "その場所はNaviFantasy AparenciaのModフォルダーではありません。",
            "Dieser Pfad ist nicht der Ordner des Mods NaviFantasy Aparencia.",
            "Ce chemin n'est pas le dossier du mod NaviFantasy Aparencia.",
        },
        ["pen_error"] = new[]
        {
            "Erro: {0}",
            "Error: {0}",
            "エラー：{0}",
            "Fehler: {0}",
            "Erreur : {0}",
        },
        ["pen_own_on"] = new[]
        {
            "Seu mod: ativo no personagem.",
            "Your mod: active on your character.",
            "自分のMod：キャラクターに適用中。",
            "Dein Mod: am Charakter aktiv.",
            "Votre mod : actif sur le personnage.",
        },
        ["pen_own_off"] = new[]
        {
            "Seu mod: não detectado no personagem.",
            "Your mod: not detected on your character.",
            "自分のMod：キャラクターに検出されません。",
            "Dein Mod: am Charakter nicht erkannt.",
            "Votre mod : non détecté sur le personnage.",
        },
        ["pen_count"] = new[]
        {
            "Fadas de outros jogadores na tela: {0}",
            "Other players' fairies on screen: {0}",
            "画面の他プレイヤーの妖精：{0}",
            "Feen anderer Spieler: {0}",
            "Fées d'autres joueurs affichées : {0}",
        },
        ["pen_pick"] = new[]
        {
            "Escolha a pasta de mods do Penumbra",
            "Choose the Penumbra mod folder",
            "PenumbraのModフォルダーを選択",
            "Penumbra-Modordner wählen",
            "Choisir le dossier des mods Penumbra",
        },
        ["pen_wrongroot"] = new[]
        {
            "Pasta errada. A pasta do Penumbra é: {0}",
            "Wrong folder. Penumbra's folder is: {0}",
            "フォルダーが違います。Penumbraのフォルダー：{0}",
            "Falscher Ordner. Der Penumbra-Ordner ist: {0}",
            "Mauvais dossier. Celui de Penumbra est : {0}",
        },
        ["pen_tutorial"] = new[]
        {
            "PASSO A PASSO\n1. Clique em \"Gerar mod para o Penumbra\" e confirme a pasta que abrir. Se precisar achá-la: Penumbra > Settings > Root Directory.\n2. No Penumbra, ative o mod \"NaviFantasy Aparencia\" no seu personagem.\n3. No chat, digite: /penumbra redraw self\n4. Aqui deve aparecer \"Seu mod: ativo no personagem\".\n5. Mudou o nome, a cor ou o modo chocobo? Clique em \"Aplicar mudança\".\n6. Para ver a fada dos amigos, marque \"Ativar\". Vocês precisam estar pareados.\n\nSOBRE AS PASTAS\nO mod é uma pasta inteira, não um arquivo solto. Ela fica direto dentro da pasta de mods do Penumbra, nunca em uma subpasta.\nEscolheu a pasta errada? Escreva o caminho certo no campo e clique em \"Aplicar mudança\".\n\nMODS NECESSÁRIOS (você e seu amigo)\n- Penumbra\n- Glamourer\n- PlayerSync ou Lightless Sync (o mesmo para os dois)\n- Navi Fantasy",
            "STEP BY STEP\n1. Click \"Create Penumbra mod\" and confirm the folder that opens. To find it: Penumbra > Settings > Root Directory.\n2. In Penumbra, enable the mod \"NaviFantasy Aparencia\" for your character.\n3. In the chat, type: /penumbra redraw self\n4. Here you should see \"Your mod: active on your character\".\n5. Changed the name, colour or chocobo mode? Click \"Apply change\".\n6. To see your friends' fairies, tick \"Enable\". You must be paired.\n\nABOUT THE FOLDERS\nThe mod is a whole folder, not a single file. It sits directly inside Penumbra's mod folder, never in a subfolder.\nPicked the wrong folder? Type the right path in the box and click \"Apply change\".\n\nREQUIRED MODS (you and your friend)\n- Penumbra\n- Glamourer\n- PlayerSync or Lightless Sync (the same for both)\n- Navi Fantasy",
            "手順\n1. 「Penumbra用のModを作成」を押し、開いたフォルダーを確定します。場所：Penumbra > Settings > Root Directory。\n2. Penumbraで「NaviFantasy Aparencia」を自分のキャラクターに有効化します。\n3. チャットに /penumbra redraw self と入力します。\n4. 「自分のMod：キャラクターに適用中」と表示されれば成功です。\n5. 名前・色・チョコボモードを変えたら「変更を適用」を押します。\n6. フレンドの妖精を見るには「有効化」にチェックします。ペアリングが必要です。\n\nフォルダーについて\nModは1つのファイルではなくフォルダー全体です。PenumbraのModフォルダーの直下に置きます。サブフォルダーは不可です。\nフォルダーを間違えた場合は、正しい場所を入力して「変更を適用」を押してください。\n\n必要なMod（自分とフレンドの両方）\n- Penumbra\n- Glamourer\n- PlayerSync または Lightless Sync（二人とも同じもの）\n- Navi Fantasy",
            "SCHRITT FÜR SCHRITT\n1. Klicke auf \"Penumbra-Mod erstellen\" und bestätige den Ordner. Zu finden unter: Penumbra > Settings > Root Directory.\n2. Aktiviere in Penumbra den Mod \"NaviFantasy Aparencia\" für deinen Charakter.\n3. Tippe im Chat: /penumbra redraw self\n4. Hier sollte \"Dein Mod: am Charakter aktiv\" stehen.\n5. Name, Farbe oder Chocobo-Modus geändert? Klicke auf \"Änderung anwenden\".\n6. Um die Feen deiner Freunde zu sehen, aktiviere das Häkchen. Ihr müsst gekoppelt sein.\n\nZU DEN ORDNERN\nDer Mod ist ein ganzer Ordner, keine einzelne Datei. Er liegt direkt im Penumbra-Modordner, nie in einem Unterordner.\nFalscher Ordner? Gib den richtigen Pfad ein und klicke auf \"Änderung anwenden\".\n\nBENÖTIGTE MODS (du und dein Freund)\n- Penumbra\n- Glamourer\n- PlayerSync oder Lightless Sync (bei beiden derselbe)\n- Navi Fantasy",
            "ÉTAPE PAR ÉTAPE\n1. Cliquez sur \"Créer le mod Penumbra\" et confirmez le dossier. Pour le trouver : Penumbra > Settings > Root Directory.\n2. Dans Penumbra, activez le mod \"NaviFantasy Aparencia\" sur votre personnage.\n3. Dans le chat, tapez : /penumbra redraw self\n4. Vous devez voir ici \"Votre mod : actif sur le personnage\".\n5. Nom, couleur ou mode chocobo changés ? Cliquez sur \"Appliquer le changement\".\n6. Pour voir les fées de vos amis, cochez \"Activer\". Vous devez être jumelés.\n\nÀ PROPOS DES DOSSIERS\nLe mod est un dossier entier, pas un fichier seul. Il se place directement dans le dossier des mods de Penumbra, jamais dans un sous-dossier.\nMauvais dossier ? Saisissez le bon chemin et cliquez sur \"Appliquer le changement\".\n\nMODS REQUIS (vous et votre ami)\n- Penumbra\n- Glamourer\n- PlayerSync ou Lightless Sync (le même pour les deux)\n- Navi Fantasy",
        },
        ["cfg_speech"] = new[]
        {
            "Duração das falas",
            "Message duration",
            "メッセージの表示時間",
            "Dauer der Nachrichten",
            "Durée des messages",
        },
        ["pen_own_disabled"] = new[]
        {
            "Seu mod: desativado. Ative-o no Penumbra.",
            "Your mod: disabled. Enable it in Penumbra.",
            "自分のMod：無効です。Penumbraで有効にしてください。",
            "Dein Mod: deaktiviert. Aktiviere ihn in Penumbra.",
            "Votre mod : désactivé. Activez-le dans Penumbra.",
        },
        ["pen_diagnose"] = new[]
        {
            "Diagnóstico",
            "Diagnostics",
            "診断",
            "Diagnose",
            "Diagnostic",
        },
        ["pen_copy"] = new[]
        {
            "Copiar",
            "Copy",
            "コピー",
            "Kopieren",
            "Copier",
        },
        ["pen_refused"] = new[]
        {
            "O Penumbra não reconheceu o mod. Use o Diagnóstico.",
            "Penumbra did not accept the mod. Use Diagnostics.",
            "PenumbraがModを認識しません。診断を使ってください。",
            "Penumbra hat den Mod nicht erkannt. Nutze die Diagnose.",
            "Penumbra n'a pas reconnu le mod. Utilisez le diagnostic.",
        },
        ["arc_empty"] = new[]
        {
            "Ninguém com o mod à vista.",
            "No one with the mod in sight.",
            "Modを使っているプレイヤーは見当たりません。",
            "Niemand mit dem Mod in Sicht.",
            "Personne avec le mod en vue.",
        },
        ["arc_off"] = new[]
        {
            "Ative “ver as fadas de outros jogadores” na aba Fada.",
            "Enable “see other players' fairies” in the Fairy tab.",
            "妖精タブで他のプレイヤーの妖精の表示を有効にしてください。",
            "Aktiviere im Feen-Tab die Feen anderer Spieler.",
            "Activez les fées des autres joueurs dans l'onglet Fée.",
        },
        ["cfg_volume"] = new[]
        {
            "Volume da fada",
            "Fairy volume",
            "妖精の音量",
            "Lautstärke der Fee",
            "Volume de la fée",
        },
        ["cfg_tips_bossonly"] = new[]
        {
            "Dicas de luta só contra chefes e inimigos especiais de FATE",
            "Fight tips only against bosses and special FATE enemies",
            "戦闘のヒントはボスとF.A.T.E.の特別な敵のみ",
            "Kampftipps nur gegen Bosse und besondere FATE-Gegner",
            "Conseils de combat seulement contre les boss et ennemis spéciaux d'ALÉA",
        },
        ["call_receive"] = new[]
        {
            "Receber mensagens de amigos pela fada",
            "Receive friends' messages through the fairy",
            "妖精を通じてフレンドのメッセージを受け取る",
            "Nachrichten von Freunden über die Fee empfangen",
            "Recevoir les messages d'amis par la fée",
        },
        ["call_note"] = new[]
        {
            "A mensagem vai por um /tell do jogo. Se o amigo não puder recebê-la pela fada, ele a verá como um tell comum.",
            "The message travels as an in-game /tell. If your friend cannot get it through the fairy, they see an ordinary tell.",
            "メッセージはゲーム内の/tellで送られます。相手の妖精が受け取れない場合は、通常のtellとして表示されます。",
            "Die Nachricht wird als /tell im Spiel verschickt. Kann dein Freund sie nicht über die Fee empfangen, sieht er einen normalen Tell.",
            "Le message passe par un /tell du jeu. Si votre ami ne peut pas le recevoir par la fée, il le voit comme un tell ordinaire.",
        },
        ["call_none"] = new[]
        {
            "Nenhum amigo ainda. Um amigo entra nesta lista quando a fada dele aparece perto de você (opção “ver as fadas de outros jogadores” ativa).",
            "No friends yet. A friend joins this list once their fairy shows up near you (with “see other players' fairies” enabled).",
            "まだ誰もいません。フレンドの妖精が近くに表示されると、この一覧に追加されます（他のプレイヤーの妖精の表示を有効にしてください）。",
            "Noch keine Freunde. Ein Freund erscheint hier, sobald seine Fee in deiner Nähe zu sehen ist (Feen anderer Spieler aktiviert).",
            "Aucun ami pour l'instant. Un ami rejoint cette liste quand sa fée apparaît près de vous (avec les fées des autres joueurs activées).",
        },
        ["call_friend"] = new[]
        {
            "Amigo",
            "Friend",
            "フレンド",
            "Freund",
            "Ami",
        },
        ["call_message"] = new[]
        {
            "Mensagem",
            "Message",
            "メッセージ",
            "Nachricht",
            "Message",
        },
        ["call_send"] = new[]
        {
            "Enviar",
            "Send",
            "送信",
            "Senden",
            "Envoyer",
        },
        ["call_remove"] = new[]
        {
            "Remover da lista",
            "Remove from list",
            "一覧から削除",
            "Aus Liste entfernen",
            "Retirer de la liste",
        },
        ["call_sending"] = new[]
        {
            "Enviando… se não confirmar, veja o aviso do jogo no chat (amigo offline, por exemplo).",
            "Sending… if it is not confirmed, check the game's notice in chat (friend offline, for instance).",
            "送信中…確認されない場合は、チャットのゲームからの通知を確認してください（相手がオフラインなど）。",
            "Wird gesendet… ohne Bestätigung bitte den Hinweis des Spiels im Chat prüfen (z. B. Freund offline).",
            "Envoi… sans confirmation, voyez l'avis du jeu dans le chat (ami hors ligne, par exemple).",
        },
        ["call_sent"] = new[]
        {
            "Mensagem enviada.",
            "Message sent.",
            "送信しました。",
            "Nachricht gesendet.",
            "Message envoyé.",
        },
        ["call_heard"] = new[]
        {
            "{0} mandou dizer que: {1}",
            "{0} says: {1}",
            "{0}さんから伝言：{1}",
            "{0} lässt ausrichten: {1}",
            "{0} vous fait dire : {1}",
        },
        ["call_out"] = new[]
        {
            "Para {0}: {1}",
            "To {0}: {1}",
            "{0}へ：{1}",
            "An {0}: {1}",
            "À {0} : {1}",
        },
        ["cfg_size"] = new[] { "Tamanho", "Size", "サイズ", "Größe", "Taille" },
        ["cfg_hp"] = new[]
        {
            "Alertar HP abaixo de",
            "Warn when HP is below",
            "HPが次の値を下回ったら通知",
            "Warnen, wenn LP unter",
            "Avertir si les PV sont sous",
        },
        ["cfg_mp"] = new[]
        {
            "Alertar mana abaixo de",
            "Warn when MP is below",
            "MPが次の値を下回ったら通知",
            "Warnen, wenn MP unter",
            "Avertir si les PM sont sous",
        },
        ["cfg_ally"] = new[]
        {
            "Healer: aliado precisa de cura abaixo de",
            "Healer: ally needs healing below",
            "ヒーラー：味方の回復が必要になる値",
            "Heiler: Verbündeter braucht Heilung unter",
            "Soigneur : un allié a besoin de soins sous",
        },
        ["cfg_dailies"] = new[]
        {
            "Lembrar das roletas diárias pendentes",
            "Remind me of pending daily roulettes",
            "未完了のデイリールーレットを通知",
            "An offene tägliche Zufallsinhalte erinnern",
            "Rappeler les roulettes quotidiennes en attente",
        },
        ["cfg_roulettes"] = new[]
        {
            "Quais roletas acompanhar",
            "Which roulettes to track",
            "対象のルーレット",
            "Welche Zufallsinhalte verfolgen",
            "Roulettes à suivre",
        },
        ["cfg_mail"] = new[]
        {
            "Avisar sobre cartas não lidas no correio",
            "Warn about unread letters in the mailbox",
            "未読の手紙を通知",
            "Vor ungelesenen Briefen warnen",
            "Prévenir en cas de lettres non lues",
        },
        ["cfg_water"] = new[]
        {
            "Lembrar de comer e beber (a cada 1h11)",
            "Remind me to eat and drink (every 1h11)",
            "食事と水分補給を通知（1時間11分ごと）",
            "Erinnerung ans Essen und Trinken (alle 1:11 h)",
            "Rappeler de manger et de boire (toutes les 1h11)",
        },
        ["cfg_language"] = new[]
        {
            "Idioma / Language",
            "Idioma / Language",
            "Idioma / Language",
            "Idioma / Language",
            "Idioma / Language",
        },

        // ------------------------------------------------------------------ chat commands
        ["cmd_help"] = new[]
        {
            "Navi Fantasy: /navi (configurações), /navi status, /navi test <hp|mp|heal|tank|boss|danger|fact|daily|mail|water|support>, /navi roulettes, /navi mail, /navi record, /navi boss",
            "Navi Fantasy: /navi (settings), /navi status, /navi test <hp|mp|heal|tank|boss|danger|fact|daily|mail|water|support>, /navi roulettes, /navi mail, /navi record, /navi boss",
            "Navi Fantasy: /navi（設定）、/navi status、/navi test <hp|mp|heal|tank|boss|danger|fact|daily|mail|water|support>、/navi roulettes、/navi mail、/navi record、/navi boss",
            "Navi Fantasy: /navi (Einstellungen), /navi status, /navi test <hp|mp|heal|tank|boss|danger|fact|daily|mail|water|support>, /navi roulettes, /navi mail, /navi record, /navi boss",
            "Navi Fantasy : /navi (paramètres), /navi status, /navi test <hp|mp|heal|tank|boss|danger|fact|daily|mail|water|support>, /navi roulettes, /navi mail, /navi record, /navi boss",
        },
        ["cmd_fact_help"] = new[]
        {
            "A Navi conta agora uma curiosidade aleatória sobre FF14 (Você sabia?).",
            "Navi tells you a random FFXIV fun fact right now (You Know FF14).",
            "ナビがFF14の豆知識をランダムに今すぐ教えてくれる（You Know FF14）。",
            "Navi erzählt dir sofort eine zufällige FFXIV-Kuriosität (You Know FF14).",
            "Navi vous raconte tout de suite une anecdote aléatoire sur FF14 (You Know FF14).",
        },
        ["cmd_usage"] = new[]
        {
            "Comandos: /navi (configurações), /navi status, /navi test <hp|mp|heal|tank|boss|danger|fact|daily|mail|water|support>, /navi roulettes, /navi mail, /navi record, /navi boss, /ykff14",
            "Commands: /navi (settings), /navi status, /navi test <hp|mp|heal|tank|boss|danger|fact|daily|mail|water|support>, /navi roulettes, /navi mail, /navi record, /navi boss, /ykff14",
            "コマンド: /navi（設定）、/navi status、/navi test <hp|mp|heal|tank|boss|danger|fact|daily|mail|water|support>、/navi roulettes、/navi mail、/navi record、/navi boss、/ykff14",
            "Befehle: /navi (Einstellungen), /navi status, /navi test <hp|mp|heal|tank|boss|danger|fact|daily|mail|water|support>, /navi roulettes, /navi mail, /navi record, /navi boss, /ykff14",
            "Commandes : /navi (paramètres), /navi status, /navi test <hp|mp|heal|tank|boss|danger|fact|daily|mail|water|support>, /navi roulettes, /navi mail, /navi record, /navi boss, /ykff14",
        },
        ["test_usage"] = new[]
        {
            "Use: /navi test <hp|mp|heal|tank|boss|danger|fact|daily|mail|water|support>",
            "Usage: /navi test <hp|mp|heal|tank|boss|danger|fact|daily|mail|water|support>",
            "使い方: /navi test <hp|mp|heal|tank|boss|danger|fact|daily|mail|water|support>",
            "Verwendung: /navi test <hp|mp|heal|tank|boss|danger|fact|daily|mail|water|support>",
            "Utilisation : /navi test <hp|mp|heal|tank|boss|danger|fact|daily|mail|water|support>",
        },
        ["pvp_off"] = new[]
        {
            "A fada está desativada no PvP.",
            "The fairy is disabled in PvP.",
            "PvPでは妖精は無効になっているよ。",
            "Die Fee ist im PvP deaktiviert.",
            "La fée est désactivée en PvP.",
        },
        ["no_char"] = new[]
        {
            "Nenhum personagem encontrado.",
            "No character found.",
            "キャラクターが見つかりません。",
            "Kein Charakter gefunden.",
            "Aucun personnage trouvé.",
        },
        ["no_facts"] = new[]
        {
            "Não encontrei nenhuma curiosidade (arquivos em Assets).",
            "No fun facts found (files in Assets).",
            "豆知識が見つかりません（Assetsのファイル）。",
            "Keine Kuriositäten gefunden (Dateien in Assets).",
            "Aucune anecdote trouvée (fichiers dans Assets).",
        },
        ["status_hello"] = new[]
        {
            "Olá, {0}! Você é {1} ({2}), função: {3}.",
            "Hello, {0}! You are {1} ({2}), role: {3}.",
            "こんにちは、{0}！あなたは{1}（{2}）、ロールは{3}だね。",
            "Hallo, {0}! Du bist {1} ({2}), Rolle: {3}.",
            "Bonjour, {0} ! Tu es {1} ({2}), rôle : {3}.",
        },
        ["role_tank"] = new[] { "Tank", "Tank", "タンク", "Tank", "Tank" },
        ["role_melee"] = new[] { "DPS corpo a corpo", "Melee DPS", "近接DPS", "Nahkampf-DPS", "DPS mêlée" },
        ["role_ranged"] = new[] { "DPS à distância", "Ranged DPS", "遠隔DPS", "Fernkampf-DPS", "DPS à distance" },
        ["role_healer"] = new[] { "Healer", "Healer", "ヒーラー", "Heiler", "Soigneur" },
        ["role_none"] = new[]
        {
            "sem função de combate",
            "no combat role",
            "戦闘ロールなし",
            "keine Kampfrolle",
            "aucun rôle de combat",
        },
        ["status_daily"] = new[]
        {
            "Roletas diárias pendentes: {0}",
            "Pending daily roulettes: {0}",
            "未完了のデイリールーレット: {0}",
            "Offene tägliche Zufallsinhalte: {0}",
            "Roulettes quotidiennes en attente : {0}",
        },
        ["none_word"] = new[] { "nenhuma", "none", "なし", "keine", "aucune" },
        ["yes"] = new[] { "sim", "yes", "はい", "ja", "oui" },
        ["no"] = new[] { "não", "no", "いいえ", "nein", "non" },
        ["pvp_on"] = new[]
        {
            "sim (fada desativada)",
            "yes (fairy disabled)",
            "はい（妖精は無効）",
            "ja (Fee deaktiviert)",
            "oui (fée désactivée)",
        },
        ["roulettes_fail"] = new[]
        {
            "Não consegui carregar a lista de roletas.",
            "Could not load the roulette list.",
            "ルーレットの一覧を読み込めませんでした。",
            "Die Liste der Zufallsinhalte konnte nicht geladen werden.",
            "Impossible de charger la liste des roulettes.",
        },
        ["done_today"] = new[] { "concluída hoje", "done today", "本日完了", "heute erledigt", "terminée aujourd'hui" },
        ["pending_word"] = new[] { "pendente", "pending", "未完了", "offen", "en attente" },
        ["tracked_tag"] = new[] { " [acompanhada]", " [tracked]", " [対象]", " [verfolgt]", " [suivie]" },
        ["mail_none_seen"] = new[]
        {
            "Nenhum elemento de HUD com \"Letter\", \"Mail\" ou \"Notification\" no nome foi visto ainda (se o plugin foi instalado com o jogo aberto, relogue).",
            "No HUD element with \"Letter\", \"Mail\" or \"Notification\" in its name has been seen yet (if the plugin was installed while the game was running, log out and back in).",
            "名前に「Letter」「Mail」「Notification」を含むHUD要素はまだ見つかっていません（ゲーム起動中にプラグインを入れた場合は、ログインし直してください）。",
            "Es wurde noch kein HUD-Element mit \"Letter\", \"Mail\" oder \"Notification\" im Namen gesehen (wurde das Plugin bei laufendem Spiel installiert, bitte neu einloggen).",
            "Aucun élément d'interface avec « Letter », « Mail » ou « Notification » dans son nom n'a encore été vu (si le plugin a été installé pendant que le jeu tournait, reconnectez-vous).",
        },
        ["visible_word"] = new[] { "visível", "visible", "表示中", "sichtbar", "visible" },
        ["hidden_word"] = new[] { "oculto", "hidden", "非表示", "versteckt", "masqué" },
        ["mail_guess"] = new[]
        {
            "Cartas não lidas (palpite): {0}",
            "Unread letters (best guess): {0}",
            "未読の手紙（推測）: {0}",
            "Ungelesene Briefe (Schätzung): {0}",
            "Lettres non lues (estimation) : {0}",
        },

        // ------------------------------------------------------------------ boss helper: messages
        ["danger_now"] = new[]
        {
            "{0}, saia daí! {1}",
            "{0}, get out! {1}",
            "{0}、そこから出て！{1}",
            "{0}, raus da! {1}",
            "{0}, sors de là ! {1}",
        },
        ["tip_circle_target_me"] = new[]
        {
            "Uma área vai cair em você: afaste-se dos aliados.",
            "An area will land on you: move away from your allies.",
            "あなたの足元に範囲攻撃が来るよ。仲間から離れて。",
            "Ein Bereich landet auf dir: Geh weg von deinen Verbündeten.",
            "Une zone va tomber sur toi : éloigne-toi de tes alliés.",
        },
        ["adv_circle_target_other"] = new[]
        {
            "Afaste-se de {0}!",
            "Move away from {0}!",
            "{0}から離れて！",
            "Geh weg von {0}!",
            "Éloigne-toi de {0} !",
        },
        ["adv_line"] = new[]
        {
            "Saia da frente do chefe: vá para o lado!",
            "Get out of the boss's front: step to the side!",
            "ボスの正面から外れて、横へ！",
            "Raus aus der Front des Bosses: Geh zur Seite!",
            "Quitte la face du boss : déplace-toi sur le côté !",
        },
        ["tip_raidwide_healer"] = new[]
        {
            "Dano em todos: prepare a cura em grupo.",
            "Damage to everyone: get your group healing ready.",
            "全体攻撃。全体回復の準備を。",
            "Schaden für alle: Bereite Gruppenheilung vor.",
            "Dégâts sur tous : prépare un soin de groupe.",
        },
        ["tip_raidwide_other"] = new[]
        {
            "Dano em todos: use uma defesa se precisar.",
            "Damage to everyone: use a defensive if you need it.",
            "全体攻撃。必要なら防御を使って。",
            "Schaden für alle: Nutze bei Bedarf eine Verteidigungsfähigkeit.",
            "Dégâts sur tous : utilise une défense si besoin.",
        },
        ["tip_buster_me_tank"] = new[]
        {
            "Golpe forte em você: use uma defesa!",
            "Heavy hit on you: use a defensive!",
            "あなたに強攻撃。防御を使って！",
            "Schwerer Treffer auf dich: Nutze eine Verteidigung!",
            "Gros coup sur toi : utilise une défense !",
        },
        ["tip_buster_me_other"] = new[]
        {
            "Golpe forte em você: use uma defesa ou fique perto do healer.",
            "Heavy hit on you: use a defensive or stay near the healer.",
            "あなたに強攻撃。防御を使うか、ヒーラーの近くにいて。",
            "Schwerer Treffer auf dich: Nutze eine Verteidigung oder bleib in der Nähe des Heilers.",
            "Gros coup sur toi : utilise une défense ou reste près du soigneur.",
        },
        ["tip_buster_other_healer"] = new[]
        {
            "{0} vai receber um golpe forte: prepare a cura.",
            "{0} is about to take a heavy hit: get a heal ready.",
            "{0}に強攻撃が来るよ。回復の準備を。",
            "{0} bekommt gleich einen schweren Treffer: Bereite eine Heilung vor.",
            "{0} va subir un gros coup : prépare un soin.",
        },
        ["tip_unknown_area"] = new[]
        {
            "Olhe o desenho vermelho no chão e saia da área.",
            "Look for the red marking on the floor and step out of the area.",
            "床の赤い範囲を確認して、そこから出て。",
            "Achte auf die rote Markierung am Boden und verlasse den Bereich.",
            "Repère la zone rouge au sol et sors de la zone.",
        },

        // ------------------------------------------------------------------ boss helper: settings and commands
        ["tab_general"] = new[] { "Geral", "General", "一般", "Allgemein", "Général" },
        ["cfg_boss_master"] = new[]
        {
            "Ativar a ajuda em lutas contra chefes",
            "Enable boss fight help",
            "ボス戦のサポートを有効にする",
            "Boss-Kampfhilfe aktivieren",
            "Activer l'aide en combat de boss",
        },
        ["cfg_alert_upcoming"] = new[]
        {
            "Avisar qual mecânica vem a seguir e como lidar",
            "Announce the next mechanic and how to handle it",
            "次のギミックと対処法を知らせる",
            "Nächste Mechanik und den Umgang damit ansagen",
            "Annoncer la prochaine mécanique et comment la gérer",
        },
        ["cfg_alert_danger"] = new[]
        {
            "Avisar quando eu estiver em perigo",
            "Warn me when I am in danger",
            "危険な場所にいるとき警告する",
            "Warnen, wenn ich in Gefahr bin",
            "Me prévenir quand je suis en danger",
        },
        ["cfg_alert_raidwide"] = new[]
        {
            "Avisar dano em todos (raidwide)",
            "Warn about damage to everyone (raidwide)",
            "全体攻撃を警告する",
            "Vor Schaden für alle warnen (Raidwide)",
            "Prévenir des dégâts sur tous (raidwide)",
        },
        ["cfg_alert_buster"] = new[]
        {
            "Avisar golpes fortes em um alvo só (tank buster)",
            "Warn about heavy single-target hits (tank buster)",
            "単体への強攻撃を警告する（タンクバスター）",
            "Vor schweren Einzelzielangriffen warnen (Tank-Buster)",
            "Prévenir des gros coups sur une cible (tank buster)",
        },
        ["cfg_boss_note"] = new[]
        {
            "As dicas são genéricas, por tipo de ataque. Dicas específicas de cada chefe podem ser acrescentadas em Assets/mechanics.json. Use /navi record para gravar os golpes de uma luta.",
            "The tips are generic, by attack type. Boss-specific tips can be added in Assets/mechanics.json. Use /navi record to record the attacks of a fight.",
            "ヒントは攻撃の種類ごとの一般的なものです。ボス専用のヒントは Assets/mechanics.json に追加できます。/navi record で戦闘中の攻撃を記録できます。",
            "Die Tipps sind allgemein, je nach Angriffsart. Boss-spezifische Tipps lassen sich in Assets/mechanics.json ergänzen. Mit /navi record werden die Angriffe eines Kampfes aufgezeichnet.",
            "Les conseils sont génériques, selon le type d'attaque. Des conseils propres à chaque boss peuvent être ajoutés dans Assets/mechanics.json. Utilise /navi record pour enregistrer les attaques d'un combat.",
        },
        ["record_on"] = new[]
        {
            "Gravando os golpes dos inimigos em: {0}",
            "Recording enemy attacks to: {0}",
            "敵の攻撃を記録中: {0}",
            "Angriffe der Gegner werden aufgezeichnet in: {0}",
            "Enregistrement des attaques ennemies dans : {0}",
        },
        ["record_off"] = new[]
        {
            "Gravação dos golpes desligada.",
            "Attack recording off.",
            "攻撃の記録をオフにしました。",
            "Aufzeichnung der Angriffe aus.",
            "Enregistrement des attaques désactivé.",
        },

        // ------------------------------------------------------------------ the fairy learns each boss
        ["learn_first"] = new[]
        {
            "Essa é minha primeira vez contra {0}. Estou com medo, mas vou dar o meu melhor!",
            "This is my first time against {0}. I'm scared, but I'll do my best!",
            "{0}と戦うのは初めてだよ。怖いけど、がんばるね！",
            "Das ist mein erstes Mal gegen {0}. Ich habe Angst, aber ich gebe mein Bestes!",
            "C'est ma première fois contre {0}. J'ai peur, mais je vais faire de mon mieux !",
        },
        ["learn_remember"] = new[]
        {
            "Eu me lembro de {0}! Agora consigo te avisar o que vem a seguir.",
            "I remember {0}! Now I can warn you about what comes next.",
            "{0}のこと、覚えてるよ！次に何が来るか教えられるね。",
            "Ich erinnere mich an {0}! Jetzt kann ich dich warnen, was als Nächstes kommt.",
            "Je me souviens de {0} ! Maintenant je peux t'avertir de ce qui arrive ensuite.",
        },
        ["tip_buster_pred_healer"] = new[]
        {
            "Golpe forte em um alvo: prepare a cura.",
            "Heavy hit on one target: get a heal ready.",
            "単体への強攻撃。回復の準備を。",
            "Schwerer Treffer auf ein Ziel: Bereite eine Heilung vor.",
            "Gros coup sur une cible : prépare un soin.",
        },
        ["tip_buster_pred_other"] = new[]
        {
            "Golpe forte em um alvo: se for em você, use uma defesa.",
            "Heavy hit on one target: if it is you, use a defensive.",
            "単体への強攻撃。自分なら防御を使って。",
            "Schwerer Treffer auf ein Ziel: Wenn du es bist, nutze eine Verteidigung.",
            "Gros coup sur une cible : si c'est toi, utilise une défense.",
        },
        ["note_hurt"] = new[]
        {
            "Essa já te machucou {0} de {1} vezes.",
            "This one has hurt you {0} out of {1} times.",
            "これは{1}回中{0}回、あなたにダメージを与えているよ。",
            "Das hat dir schon {0} von {1} Mal wehgetan.",
            "Celle-ci t'a déjà blessé {0} fois sur {1}.",
        },
        ["note_killed"] = new[]
        {
            "Essa já te derrubou antes!",
            "This one has knocked you down before!",
            "これで前に倒されたことがあるよ！",
            "Das hat dich schon einmal umgehauen!",
            "Celle-ci t'a déjà mis à terre !",
        },
        ["cfg_learning"] = new[]
        {
            "A fada aprende cada chefe e melhora as dicas a cada luta",
            "The fairy learns each boss and improves her tips with every fight",
            "妖精はボスごとに学習し、戦うたびにヒントが良くなる",
            "Die Fee lernt jeden Boss kennen und verbessert ihre Tipps mit jedem Kampf",
            "La fée apprend chaque boss et améliore ses conseils à chaque combat",
        },
        ["cfg_predict"] = new[]
        {
            "Avisar o golpe antes de ele começar (com base no que ela aprendeu)",
            "Announce the attack before it starts (based on what she learned)",
            "学習した内容をもとに、攻撃が始まる前に知らせる",
            "Angriff vor dem Start ansagen (anhand des Gelernten)",
            "Annoncer l'attaque avant qu'elle ne commence (selon ce qu'elle a appris)",
        },
        ["cfg_forget"] = new[]
        {
            "Apagar tudo o que ela aprendeu",
            "Erase everything she has learned",
            "学習した内容をすべて消す",
            "Alles Gelernte löschen",
            "Effacer tout ce qu'elle a appris",
        },
        ["cfg_forget_confirm"] = new[]
        {
            "Clique de novo para confirmar",
            "Click again to confirm",
            "もう一度クリックして確定",
            "Zur Bestätigung erneut klicken",
            "Clique à nouveau pour confirmer",
        },
        ["forget_done"] = new[]
        {
            "Tudo o que a fada aprendeu foi apagado.",
            "Everything the fairy learned has been erased.",
            "妖精が学習した内容をすべて消しました。",
            "Alles, was die Fee gelernt hat, wurde gelöscht.",
            "Tout ce que la fée a appris a été effacé.",
        },
        ["status_learned"] = new[]
        {
            "Chefes que ela já conhece: {0}",
            "Bosses she already knows: {0}",
            "覚えているボス: {0}体",
            "Bereits bekannte Bosse: {0}",
            "Boss déjà connus : {0}",
        },

        // ------------------------------------------------------------------ ground areas + what worked last time
        ["tip_circle_ground"] = new[]
        {
            "Uma área vai cair no chão: saia da marca vermelha.",
            "An area will land on the floor: step out of the red marking.",
            "床に範囲攻撃が来るよ。赤い範囲から出て。",
            "Ein Bereich landet auf dem Boden: Verlasse die rote Markierung.",
            "Une zone va tomber au sol : sors de la marque rouge.",
        },
        ["adv_circle_ground"] = new[]
        {
            "Saia da marca no chão!",
            "Get out of the marking on the floor!",
            "床の範囲から出て！",
            "Raus aus der Markierung am Boden!",
            "Sors de la marque au sol !",
        },
        ["learn_stack"] = new[]
        {
            "Da última vez, ficar perto de {0} funcionou.",
            "Last time, staying close to {0} worked.",
            "前回は{0}の近くにいてうまくいったよ。",
            "Letztes Mal hat es geholfen, bei {0} zu bleiben.",
            "La dernière fois, rester près de {0} a fonctionné.",
        },
        ["learn_avoid"] = new[]
        {
            "Da última vez, ficar longe de {0} funcionou.",
            "Last time, staying away from {0} worked.",
            "前回は{0}から離れていてうまくいったよ。",
            "Letztes Mal hat es geholfen, Abstand zu {0} zu halten.",
            "La dernière fois, rester loin de {0} a fonctionné.",
        },
        ["learn_behind"] = new[]
        {
            "Da última vez, ficar atrás ou ao lado do chefe funcionou.",
            "Last time, staying behind or beside the boss worked.",
            "前回はボスの後ろか横にいてうまくいったよ。",
            "Letztes Mal hat es geholfen, hinter oder neben dem Boss zu bleiben.",
            "La dernière fois, rester derrière ou sur le côté du boss a fonctionné.",
        },
        ["sector_front"] = new[] { "na frente do chefe", "in front of the boss", "ボスの正面", "vor dem Boss", "devant le boss" },
        ["sector_behind"] = new[] { "atrás do chefe", "behind the boss", "ボスの後ろ", "hinter dem Boss", "derrière le boss" },
        ["sector_side"] = new[] { "ao lado do chefe", "beside the boss", "ボスの横", "neben dem Boss", "à côté du boss" },
        ["boss_cast_tip"] = new[]
        {
            "{1} vem aí! {2}",
            "{1} incoming! {2}",
            "{1}が来るよ！{2}",
            "{1} kommt! {2}",
            "{1} arrive ! {2}",
        },
        ["adv_circle_caster"] = new[]
        {
            "Afaste-se do chefe agora!",
            "Get away from the boss now!",
            "今すぐボスから離れて！",
            "Geh sofort weg vom Boss!",
            "Éloigne-toi du boss tout de suite !",
        },
        ["tip_circle_caster"] = new[]
        {
            "Área em volta do chefe: saia de perto dele.",
            "Area around the boss: get away from it.",
            "ボスの周囲に範囲攻撃。ボスから離れて。",
            "Bereich um den Boss: Geh weg von ihm.",
            "Zone autour du boss : éloigne-toi de lui.",
        },
        ["tip_circle_caster_h"] = new[]
        {
            "Área em volta do chefe: fique longe dele para curar em segurança.",
            "Area around the boss: stay away from it so you can heal safely.",
            "ボスの周囲に範囲攻撃。離れて、安全な場所から回復して。",
            "Bereich um den Boss: Halte Abstand und heile aus sicherer Entfernung.",
            "Zone autour du boss : reste à distance et soigne en sécurité.",
        },
        ["tip_circle_caster_t"] = new[]
        {
            "Área em volta do chefe: use uma defesa se não puder sair.",
            "Area around the boss: use a defensive if you can't step out.",
            "ボスの周囲に範囲攻撃。離れられないなら防御を使って。",
            "Bereich um den Boss: Nutze eine Verteidigung, wenn du nicht rauskommst.",
            "Zone autour du boss : utilise une défense si tu ne peux pas sortir.",
        },
        ["tip_line"] = new[]
        {
            "Linha na frente do chefe: saia da frente, vá para o lado.",
            "A line in front of the boss: get out of its front and step aside.",
            "ボスの正面に直線攻撃。正面から外れて、横へ。",
            "Linie vor dem Boss: Raus aus der Front, geh zur Seite.",
            "Ligne devant le boss : quitte sa face et va sur le côté.",
        },
        ["tip_line_h"] = new[]
        {
            "Linha na frente do chefe: saia da frente e cure de lado.",
            "A line in front of the boss: leave its front and heal from the side.",
            "ボスの正面に直線攻撃。正面を外れて、横から回復して。",
            "Linie vor dem Boss: Verlasse die Front und heile von der Seite.",
            "Ligne devant le boss : quitte sa face et soigne depuis le côté.",
        },
        ["tip_line_t"] = new[]
        {
            "Linha na frente do chefe: gire ele para longe do grupo.",
            "A line in front of the boss: turn it away from the group.",
            "ボスの正面に直線攻撃。ボスをパーティーから外へ向けて。",
            "Linie vor dem Boss: Dreh ihn von der Gruppe weg.",
            "Ligne devant le boss : oriente-le loin du groupe.",
        },
        ["tip_cone"] = new[]
        {
            "Leque na frente do chefe: fique atrás ou ao lado dele.",
            "A cone in front of the boss: stay behind or beside it.",
            "ボスの前方に扇状の攻撃。後ろか横にいて。",
            "Kegel vor dem Boss: Bleib hinter oder neben ihm.",
            "Cône devant le boss : reste derrière ou sur le côté.",
        },
        ["tip_cone_h"] = new[]
        {
            "Leque na frente do chefe: fique atrás ou de lado e cure de lá.",
            "A cone in front of the boss: stay behind or beside it and heal from there.",
            "ボスの前方に扇状の攻撃。後ろか横から回復して。",
            "Kegel vor dem Boss: Bleib hinter oder neben ihm und heile von dort.",
            "Cône devant le boss : reste derrière ou sur le côté et soigne de là.",
        },
        ["tip_cone_t"] = new[]
        {
            "Leque na frente do chefe: vire ele para longe do grupo.",
            "A cone in front of the boss: turn it away from the group.",
            "ボスの前方に扇状の攻撃。ボスをパーティーから外へ向けて。",
            "Kegel vor dem Boss: Dreh ihn von der Gruppe weg.",
            "Cône devant le boss : oriente-le loin du groupe.",
        },
        ["learn_far"] = new[]
        {
            "Da última vez, ficar bem longe do chefe funcionou.",
            "Last time, staying well away from the boss worked.",
            "前回はボスからしっかり離れていてうまくいったよ。",
            "Letztes Mal hat es geholfen, weit weg vom Boss zu bleiben.",
            "La dernière fois, rester bien loin du boss a fonctionné.",
        },
        ["learn_near"] = new[]
        {
            "Da última vez, ficar colado no chefe funcionou.",
            "Last time, staying right next to the boss worked.",
            "前回はボスのすぐそばにいてうまくいったよ。",
            "Letztes Mal hat es geholfen, direkt am Boss zu bleiben.",
            "La dernière fois, rester collé au boss a fonctionné.",
        },
        ["learn_spot"] = new[]
        {
            "Da última vez você ficou {0} e não tomou dano.",
            "Last time you stood {0} and took no damage.",
            "前回は{0}にいて、ダメージを受けなかったよ。",
            "Letztes Mal standest du {0} und hast keinen Schaden genommen.",
            "La dernière fois, tu étais {0} et tu n'as pas pris de dégâts.",
        },
        ["pred_sure"] = new[]
        {
            "Vem aí: {1}! {2}",
            "Coming up: {1}! {2}",
            "もうすぐ{1}が来るよ！{2}",
            "Gleich kommt {1}! {2}",
            "{1} arrive bientôt ! {2}",
        },
        ["pred_maybe"] = new[]
        {
            "Se bem me lembro, vem {1} em breve. {2}",
            "If I remember right, {1} is coming. {2}",
            "たしか、そろそろ{1}が来るはず。{2}",
            "Wenn ich mich recht erinnere, kommt bald {1}. {2}",
            "Si je me souviens bien, {1} arrive bientôt. {2}",
        },
        ["status_area"] = new[]
        {
            "Território: tipo {0} | zona segura: {1}",
            "Territory: type {0} | safe area: {1}",
            "エリア: タイプ{0} | 安全地帯: {1}",
            "Gebiet: Typ {0} | sichere Zone: {1}",
            "Zone : type {0} | zone sûre : {1}",
        },
        ["status_timer"] = new[]
        {
            "Contador de curiosidade: {0}/60 min",
            "Fun fact timer: {0}/60 min",
            "豆知識タイマー: {0}/60分",
            "Kuriositäten-Timer: {0}/60 Min.",
            "Minuteur d'anecdote : {0}/60 min",
        },
        ["status_vitals"] = new[]
        {
            "HP {0}/{1} | MP {2}/{3}",
            "HP {0}/{1} | MP {2}/{3}",
            "HP {0}/{1} | MP {2}/{3}",
            "LP {0}/{1} | MP {2}/{3}",
            "PV {0}/{1} | PM {2}/{3}",
        },
        ["status_group"] = new[]
        {
            "Grupo: {0} | PvP: {1} | em combate: {2}",
            "Party: {0} | PvP: {1} | in combat: {2}",
            "パーティ: {0} | PvP: {1} | 戦闘中: {2}",
            "Gruppe: {0} | PvP: {1} | im Kampf: {2}",
            "Groupe : {0} | PvP : {1} | en combat : {2}",
        },
        ["ally_heal_many"] = new[]
        {
            "{0} precisam de cura!",
            "{0} need healing!",
            "{0}に回復が必要だよ！",
            "{0} brauchen Heilung!",
            "{0} ont besoin de soins !",
        },
        ["list_sep"] = new[]
        {
            ", ",
            ", ",
            "、",
            ", ",
            ", ",
        },
        ["list_and"] = new[]
        {
            " e ",
            " and ",
            "と",
            " und ",
            " et ",
        },
        ["cfg_support"] = new[]
        {
            "Mensagens de apoio quando meu personagem cair",
            "Supportive messages when my character goes down",
            "キャラクターが倒れたときに励ましのメッセージを出す",
            "Aufmunternde Nachrichten, wenn mein Charakter fällt",
            "Messages d'encouragement quand mon personnage tombe",
        },
        ["support_01"] = new[]
        {
            "Tudo bem, {0}. Isso acontece com todo mundo.",
            "It's okay, {0}. It happens to everyone.",
            "大丈夫だよ、{0}。誰にでもあることだから。",
            "Alles gut, {0}. Das passiert jedem.",
            "Ça va aller, {0}. Ça arrive à tout le monde.",
        },
        ["support_02"] = new[]
        {
            "Respira fundo. A gente tenta de novo.",
            "Take a deep breath. We'll try again.",
            "深呼吸しよう。もう一回やってみよう。",
            "Atme tief durch. Wir versuchen es noch mal.",
            "Respire à fond. On réessaie.",
        },
        ["support_03"] = new[]
        {
            "Você está indo bem, mesmo caindo.",
            "You're doing well, even when you fall.",
            "倒れても、ちゃんとできているよ。",
            "Du machst das gut, auch wenn du fällst.",
            "Tu t'en sors bien, même quand tu tombes.",
        },
        ["support_04"] = new[]
        {
            "Cair faz parte de aprender a luta.",
            "Falling is part of learning the fight.",
            "倒れるのも、戦いを覚える大事な一部だよ。",
            "Hinfallen gehört zum Lernen des Kampfes.",
            "Tomber fait partie de l'apprentissage du combat.",
        },
        ["support_05"] = new[]
        {
            "Sem pressa. Eu espero você.",
            "No rush. I'll wait for you.",
            "急がなくていいよ。待ってるからね。",
            "Keine Eile. Ich warte auf dich.",
            "Pas de pression. Je t'attends.",
        },
        ["support_06"] = new[]
        {
            "Cada tentativa te ensina algo novo.",
            "Every try teaches you something new.",
            "挑戦するたびに、新しいことがわかるよ。",
            "Jeder Versuch lehrt dich etwas Neues.",
            "Chaque essai t'apprend quelque chose de nouveau.",
        },
        ["support_07"] = new[]
        {
            "Não foi culpa sua, {0}.",
            "It wasn't your fault, {0}.",
            "{0}のせいじゃないよ。",
            "Es war nicht deine Schuld, {0}.",
            "Ce n'est pas ta faute, {0}.",
        },
        ["support_08"] = new[]
        {
            "Quando quiser, a gente volta.",
            "Whenever you want, we go back.",
            "準備ができたら、また行こうね。",
            "Wann immer du willst, gehen wir zurück.",
            "Quand tu veux, on y retourne.",
        },
        ["support_09"] = new[]
        {
            "Eu continuo aqui com você, {0}.",
            "I'm still here with you, {0}.",
            "{0}、わたしはずっとここにいるよ。",
            "Ich bin immer noch bei dir, {0}.",
            "Je suis toujours là avec toi, {0}.",
        },
        ["support_10"] = new[]
        {
            "Uma pausa curta também ajuda.",
            "A short break helps too.",
            "ちょっと休むのもいいよ。",
            "Eine kurze Pause hilft auch.",
            "Une petite pause aide aussi.",
        },
        ["support_11"] = new[]
        {
            "Você já chegou longe. Vamos mais uma vez.",
            "You've come this far. Let's go once more.",
            "ここまで来られたんだよ。もう一回行こう。",
            "Du bist schon so weit gekommen. Noch einmal!",
            "Tu as déjà fait tout ce chemin. Encore une fois !",
        },
        ["support_12"] = new[]
        {
            "Ei, {0}, você é mais forte do que pensa.",
            "Hey {0}, you're stronger than you think.",
            "ねえ{0}、思っているよりずっと強いよ。",
            "Hey {0}, du bist stärker, als du denkst.",
            "Tu as plus de force que tu ne le crois, {0}.",
        },
        ["support_13"] = new[]
        {
            "Errar é normal. Eu também erro!",
            "Mistakes are normal. I make them too!",
            "失敗は普通だよ。わたしもするもん！",
            "Fehler sind normal. Ich mache sie auch!",
            "Se tromper est normal. Moi aussi, ça m'arrive !",
        },
        ["support_14"] = new[]
        {
            "Beba uma água e volte com calma.",
            "Have some water and come back calmly.",
            "お水を飲んで、落ち着いて戻ろうね。",
            "Trink etwas Wasser und komm in Ruhe zurück.",
            "Bois un peu d'eau et reviens calmement.",
        },
        ["support_15"] = new[]
        {
            "Foi só um tombo. Vamos de novo!",
            "Just a tumble. Let's go again!",
            "ちょっと転んだだけ。もう一回行こう！",
            "Nur ein kleiner Sturz. Nochmal!",
            "Juste une petite chute. On y retourne !",
        },
        ["support_16"] = new[]
        {
            "Eu acredito em você, {0}.",
            "I believe in you, {0}.",
            "{0}のこと、信じてるよ。",
            "Ich glaube an dich, {0}.",
            "Je crois en toi, {0}.",
        },
        ["support_17"] = new[]
        {
            "Da próxima vez vai ser mais fácil.",
            "Next time will be easier.",
            "次はもっと楽になるよ。",
            "Beim nächsten Mal wird es leichter.",
            "La prochaine fois sera plus facile.",
        },
        ["support_18"] = new[]
        {
            "Respire. Nada aqui é urgente.",
            "Breathe. Nothing here is urgent.",
            "息をして。急ぐことなんてないよ。",
            "Atme. Hier ist nichts eilig.",
            "Respire. Rien n'est urgent ici.",
        },
        ["support_19"] = new[]
        {
            "Você aprendeu mais um pedacinho da luta.",
            "You learned a bit more of the fight.",
            "戦いのことが、また少しわかったね。",
            "Du hast wieder ein Stück vom Kampf gelernt.",
            "Tu as appris un peu plus sur ce combat.",
        },
        ["support_20"] = new[]
        {
            "Tá tudo bem. Estou ao seu lado.",
            "It's all good. I'm by your side.",
            "大丈夫。そばにいるよ。",
            "Alles gut. Ich bin an deiner Seite.",
            "Tout va bien. Je suis à tes côtés.",
        },
        ["support_21"] = new[]
        {
            "Sem julgamentos. Só um novo começo.",
            "No judgment. Just a fresh start.",
            "責めたりしないよ。ただの新しいスタートだよ。",
            "Kein Urteil. Nur ein neuer Anfang.",
            "Pas de jugement. Juste un nouveau départ.",
        },
        ["support_22"] = new[]
        {
            "Boa tentativa, {0}! Vamos de novo?",
            "Nice try, {0}! Again?",
            "いい挑戦だったよ、{0}！もう一回行く？",
            "Guter Versuch, {0}! Nochmal?",
            "Bel essai, {0} ! On recommence ?",
        },
        ["cfg_combat_bossonly"] = new[]
        {
            "Alertas de vida, mana e aliados só em lutas contra chefes",
            "HP, MP and ally alerts only in boss fights",
            "HP・MP・味方のアラートはボス戦のときだけ",
            "LP-, MP- und Verbündeten-Warnungen nur in Bosskämpfen",
            "Alertes de PV, PM et d'alliés seulement pendant les combats de boss",
        },
        ["boss_force_on"] = new[]
        {
            "Modo chefe forçado: qualquer luta conta como luta de chefe.",
            "Boss mode forced: any fight counts as a boss fight.",
            "ボスモード強制：どの戦闘もボス戦として扱います。",
            "Boss-Modus erzwungen: Jeder Kampf zählt als Bosskampf.",
            "Mode boss forcé : tout combat compte comme un combat de boss.",
        },
        ["boss_force_off"] = new[]
        {
            "Modo chefe forçado desligado.",
            "Forced boss mode off.",
            "ボスモード強制をオフにしました。",
            "Erzwungener Boss-Modus aus.",
            "Mode boss forcé désactivé.",
        },
        ["status_boss"] = new[]
        {
            "Luta de chefe: {0} ({1})",
            "Boss fight: {0} ({1})",
            "ボス戦: {0}（{1}）",
            "Bosskampf: {0} ({1})",
            "Combat de boss : {0} ({1})",
        },
        ["tab_boss"] = new[]
        {
            "Chefes",
            "Boss fights",
            "ボス戦",
            "Bosskämpfe",
            "Combats de boss",
        },
        ["tip_circle_target_other"] = new[]
        {
            "{0} foi marcado: afaste-se dele ou, se for golpe em grupo, aproxime-se.",
            "{0} was marked: stay away from them or, if it's a group hit, move in close.",
            "{0}が狙われているよ。離れて。全員で受ける攻撃なら近づいて。",
            "{0} wurde markiert: Halte Abstand – oder geh nah ran, wenn es ein Gruppenangriff ist.",
            "{0} est marqué : éloigne-toi, ou rapproche-toi si c'est une attaque de groupe.",
        },
        ["tip_spread"] = new[]
        {
            "Todos foram marcados: espalhem-se, cada um longe dos aliados.",
            "Everyone was marked: spread out, each one away from the others.",
            "全員にマーカー。散開して、味方から離れて。",
            "Alle wurden markiert: Verteilt euch, jeder weg von den anderen.",
            "Tout le monde est marqué : dispersez-vous, chacun loin des autres.",
        },
        ["tip_push"] = new[]
        {
            "Pode te empurrar ou puxar. Cuidado com a beirada!",
            "It can push or pull you. Watch the edge!",
            "押されたり引かれたりするかも。端に気をつけて！",
            "Das kann dich schieben oder ziehen. Vorsicht am Rand!",
            "Ça peut te pousser ou t'attirer. Attention au bord !",
        },
    };
}
