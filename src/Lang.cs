using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

// Textes de l'interface. Le texte français sert de clé ; langue.txt retient le choix.
static class L
{
    public class Language { public string Code, Name, Steam, Ms; } // Steam, Ms : noms de la langue chez eux

    public static readonly Language[] All = {
        new Language { Code = "en", Name = "English", Steam = "english", Ms = "en-us" },
        new Language { Code = "fr", Name = "Français", Steam = "french", Ms = "fr-fr" },
        new Language { Code = "es", Name = "Español", Steam = "spanish", Ms = "es-es" },
        new Language { Code = "de", Name = "Deutsch", Steam = "german", Ms = "de-de" },
        new Language { Code = "zh", Name = "简体中文", Steam = "schinese", Ms = "zh-cn" } };

    static string LangFile { get { return Path.Combine(Library.Dir, "langue.txt"); } }

    // null tant que rien n'a été choisi.
    public static Language Saved()
    {
        return File.Exists(LangFile) ? All.FirstOrDefault(l => l.Code == File.ReadAllText(LangFile).Trim()) : null;
    }

    static Language OfWindows()
    {
        return All.FirstOrDefault(l => l.Code == CultureInfo.CurrentUICulture.TwoLetterISOLanguageName) ?? All[0];
    }

    static Language current;
    public static Language Current { get { return current ?? (current = Saved() ?? OfWindows()); } }

    public static void Choose(Language l)
    {
        current = l;
        Directory.CreateDirectory(Library.Dir);
        File.WriteAllText(LangFile, l.Code);
    }

    public static CultureInfo Culture { get { return CultureInfo.GetCultureInfo(Current.Ms); } }

    // Pays de Windows, pour les magasins en ligne.
    public static string Country
    {
        get { var c = RegionInfo.CurrentRegion.TwoLetterISORegionName; return c.Length == 2 && c.All(char.IsLetter) ? c : "US"; }
    }

    public static string T(string fr, params object[] args)
    {
        string[] t;
        int i = Array.FindIndex(Order, c => c == Current.Code);
        var s = i >= 0 && Table.TryGetValue(fr, out t) ? t[i] : fr;
        return args.Length == 0 ? s : string.Format(Culture, s, args);
    }

    static readonly string[] Order = { "en", "es", "de", "zh" };
    static readonly Dictionary<string, string[]> Table = new Dictionary<string, string[]>
    {
        // Colonne de gauche
        { "Tous les jeux", new[] { "All games", "Todos los juegos", "Alle Spiele", "所有游戏" } },
        { "Favoris", new[] { "Favorites", "Favoritos", "Favoriten", "收藏" } },
        { "Reprendre", new[] { "Resume", "Seguir jugando", "Weiterspielen", "继续游戏" } },
        { "Action & aventure", new[] { "Action & adventure", "Acción y aventura", "Action & Abenteuer", "动作与冒险" } },
        { "Tir", new[] { "Shooter", "Disparos", "Shooter", "射击" } },
        { "Horreur", new[] { "Horror", "Terror", "Horror", "恐怖" } },
        { "RPG", new[] { "RPG", "RPG", "Rollenspiele", "角色扮演" } },
        { "Survie", new[] { "Survival", "Supervivencia", "Survival", "生存" } },
        { "Coop entre amis", new[] { "Co-op with friends", "Coop con amigos", "Koop mit Freunden", "好友合作" } },
        { "Course & conduite", new[] { "Racing & driving", "Carreras y conducción", "Rennen & Fahren", "竞速与驾驶" } },
        { "Gestion & simulation", new[] { "Management & sim", "Gestión y simulación", "Aufbau & Simulation", "经营与模拟" } },
        { "Autres", new[] { "Other", "Otros", "Sonstige", "其他" } },
        { "Afficher les jeux non installés", new[] { "Show games that aren't installed", "Mostrar los juegos no instalados", "Nicht installierte Spiele anzeigen", "显示未安装的游戏" } },
        { "Masquer les jeux non installés", new[] { "Hide games that aren't installed", "Ocultar los juegos no instalados", "Nicht installierte Spiele ausblenden", "隐藏未安装的游戏" } },
        { "Changer de langue", new[] { "Change language", "Cambiar de idioma", "Sprache ändern", "更改语言" } },
        { "Mettre à jour ({0})", new[] { "Update ({0})", "Actualizar ({0})", "Aktualisieren ({0})", "更新 ({0})" } },
        { "Téléchargement…", new[] { "Downloading…", "Descargando…", "Wird heruntergeladen…", "正在下载…" } },
        { "Réessayer la mise à jour", new[] { "Retry the update", "Reintentar la actualización", "Update erneut versuchen", "重试更新" } },
        { "Le fichier téléchargé est incomplet ou modifié : mise à jour annulée.", new[] { "The downloaded file is incomplete or altered: update canceled.", "El archivo descargado está incompleto o alterado: actualización cancelada.", "Die heruntergeladene Datei ist unvollständig oder verändert: Update abgebrochen.", "下载的文件不完整或已被修改：更新已取消。" } },

        // Haut de la fenêtre et liste
        { "Rechercher un jeu", new[] { "Search for a game", "Buscar un juego", "Spiel suchen", "搜索游戏" } },
        { "Chercher les nouveaux jeux (F5)", new[] { "Look for new games (F5)", "Buscar juegos nuevos (F5)", "Nach neuen Spielen suchen (F5)", "查找新游戏 (F5)" } },
        { "Actualiser", new[] { "Refresh", "Actualizar", "Aktualisieren", "刷新" } },
        { "Recherche…", new[] { "Searching…", "Buscando…", "Suche…", "正在搜索…" } },
        { "Images…", new[] { "Pictures…", "Imágenes…", "Bilder…", "图片…" } },
        { "Bibliothèque…", new[] { "Library…", "Biblioteca…", "Bibliothek…", "游戏库…" } },
        { "Non installé", new[] { "Not installed", "No instalado", "Nicht installiert", "未安装" } },
        { "Mise à jour", new[] { "Update", "Actualización", "Update", "有更新" } },
        { "Nouvelle mise à jour disponible", new[] { "New update available", "Nueva actualización disponible", "Neues Update verfügbar", "有新的更新" } },
        { "Aucun favori pour l’instant : ouvre la fiche d’un jeu pour l’ajouter.", new[] { "No favorites yet: open a game's page to add it.", "Aún no hay favoritos: abre la ficha de un juego para añadirlo.", "Noch keine Favoriten: Öffne die Seite eines Spiels, um es hinzuzufügen.", "还没有收藏：打开游戏页面即可添加。" } },
        { "Aucun jeu trouvé", new[] { "No games found", "No se ha encontrado ningún juego", "Keine Spiele gefunden", "未找到游戏" } },

        // Fiche
        { "Retour", new[] { "Back", "Volver", "Zurück", "返回" } },
        { "Jouer", new[] { "Play", "Jugar", "Spielen", "开始游戏" } },
        { "Installer", new[] { "Install", "Instalar", "Installieren", "安装" } },
        { "Ouvert dans {0}", new[] { "Opened in {0}", "Abierto en {0}", "In {0} geöffnet", "已在 {0} 中打开" } },
        { "Dans tes favoris", new[] { "In your favorites", "En tus favoritos", "In deinen Favoriten", "已收藏" } },
        { "Ajouter aux favoris", new[] { "Add to favorites", "Añadir a favoritos", "Zu Favoriten hinzufügen", "添加到收藏" } },
        { "Chargement de la fiche…", new[] { "Loading details…", "Cargando la ficha…", "Details werden geladen…", "正在加载详情…" } },
        { "Pas de fiche trouvée pour ce jeu.", new[] { "No details found for this game.", "No se ha encontrado información sobre este juego.", "Keine Details zu diesem Spiel gefunden.", "未找到该游戏的详情。" } },
        { "Fiche indisponible : pas de connexion.", new[] { "Details unavailable: no connection.", "Ficha no disponible: sin conexión.", "Details nicht verfügbar: keine Verbindung.", "无法获取详情：没有网络连接。" } },
        { "Jamais joué", new[] { "Never played", "Nunca jugado", "Noch nie gespielt", "从未玩过" } },
        { "Temps de jeu compté à partir du prochain lancement d’ici", new[] { "Playtime is counted from the next time you launch it here", "El tiempo de juego se contará desde el próximo inicio desde aquí", "Spielzeit wird ab dem nächsten Start von hier gezählt", "从下次在此启动开始计算游戏时间" } },
        { "Moins d’une minute de jeu", new[] { "Less than a minute played", "Menos de un minuto jugado", "Weniger als eine Minute gespielt", "游戏时间不到一分钟" } },
        { "{0} min de jeu", new[] { "{0} min played", "{0} min jugados", "{0} Min. gespielt", "已玩 {0} 分钟" } },
        { "{0:N0} h {1:00} de jeu", new[] { "{0:N0} h {1:00} min played", "{0:N0} h {1:00} min jugados", "{0:N0} Std. {1:00} Min. gespielt", "已玩 {0:N0} 小时 {1:00} 分钟" } },
        { "dernière partie le {0:d MMMM yyyy}", new[] { "last played {0:MMMM d, yyyy}", "última partida el {0:d 'de' MMMM 'de' yyyy}", "zuletzt gespielt am {0:d. MMMM yyyy}", "上次游戏：{0:yyyy年M月d日}" } },
        { "{0} % d’avis positifs sur Steam ({1:N0} avis)", new[] { "{0}% positive reviews on Steam ({1:N0} reviews)", "{0} % de reseñas positivas en Steam ({1:N0} reseñas)", "{0} % positive Rezensionen auf Steam ({1:N0} Rezensionen)", "Steam 好评率 {0}%（{1:N0} 篇评测）" } },
        { "{0:0.0} sur 5 dans le Microsoft Store ({1:N0} avis)", new[] { "{0:0.0} out of 5 on the Microsoft Store ({1:N0} ratings)", "{0:0.0} de 5 en Microsoft Store ({1:N0} valoraciones)", "{0:0.0} von 5 im Microsoft Store ({1:N0} Bewertungen)", "Microsoft Store 评分 {0:0.0}/5（{1:N0} 个评分）" } },
        { "Partage familial Steam", new[] { "Steam family sharing", "Préstamo familiar de Steam", "Steam-Familienbibliothek", "Steam 家庭共享" } },
        { "Inclus dans le PC Game Pass", new[] { "Included with PC Game Pass", "Incluido en PC Game Pass", "Im PC Game Pass enthalten", "包含在 PC Game Pass 中" } },
        { "Aussi disponible sur : {0}", new[] { "Also available on: {0}", "También disponible en: {0}", "Auch verfügbar bei: {0}", "也可在此平台获取：{0}" } },
        { "Solo", new[] { "Single-player", "Un jugador", "Einzelspieler", "单人" } },
        { "Multijoueur en ligne", new[] { "Online multiplayer", "Multijugador en línea", "Online-Mehrspieler", "在线多人" } },
        { "Coopération en ligne", new[] { "Online co-op", "Cooperativo en línea", "Online-Koop", "在线合作" } },
        { "Coopération locale", new[] { "Local co-op", "Cooperativo local", "Lokaler Koop", "本地合作" } },

        // Menu du clic droit
        { "Favori", new[] { "Favorite", "Favorito", "Favorit", "收藏" } },
        { "Changer l’image…", new[] { "Change picture…", "Cambiar la imagen…", "Bild ändern…", "更换图片…" } },
        { "Retirer de la liste", new[] { "Remove from the list", "Quitar de la lista", "Aus der Liste entfernen", "从列表中移除" } },
    };
}
