using System.Collections.Generic;
using System.Globalization;

namespace BallanceHD
{
    static class Version
    {
        public const string Text = "2.4.0";
        public const string BallancePlayer = "0.3.9";
    }

    /// <summary>UI texts, German or English: the Windows display language, or the choice under Game.</summary>
    static class T
    {
        public static readonly bool WindowsGerman = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "de";
        public static bool German = WindowsGerman;
        public static string Language = "auto";     // auto | en | de

        public static void SetLanguage(string lang)
        {
            lang = (lang ?? "auto").Trim().ToLowerInvariant();
            Language = lang == "en" || lang == "de" ? lang : "auto";
            German = Language == "auto" ? WindowsGerman : Language == "de";
        }

        public static string Get(string key, params object[] args)
        {
            string[] pair;
            if (!Texts.TryGetValue(key, out pair))
                return key;
            var s = German ? pair[0] : pair[1];
            return args.Length > 0 ? string.Format(s, args) : s;
        }

        static readonly Dictionary<string, string[]> Texts = new Dictionary<string, string[]>
        {
            // game check
            { "chk_nodir", new[] { "Ordner nicht gefunden.", "Folder not found." } },
            { "chk_missing", new[] { "{0} fehlt.", "{0} is missing." } },
            { "chk_gog", new[] { "Ballance (GOG-Version) erkannt.", "Ballance (GOG release) detected." } },
            { "chk_steam", new[] { "Ballance (Steam-Version) erkannt.", "Ballance (Steam release) detected." } },
            { "chk_other", new[] { "Ballance erkannt (unbekannte Version – sollte funktionieren).", "Ballance detected (unknown release – should work)." } },

            // launcher frame
            { "title", new[] { "Ballance - HD Launcher", "Ballance - HD Launcher" } },
            { "credits", new[] { "Made by BockwurstWilly using generative AI", "Made by BockwurstWilly using generative AI" } },
            { "nav_start", new[] { "Start", "Start" } },
            { "nav_gfx", new[] { "Grafik", "Graphics" } },
            { "nav_pad", new[] { "Controller", "Controller" } },
            { "nav_map", new[] { "Belegung", "Layout" } },
            { "nav_game", new[] { "Spiel", "Game" } },
            { "nav_info", new[] { "Extras", "Extras" } },
            { "gfx_fps_limit", new[] { "Auto · {0} FPS", "Auto · {0} FPS" } },
            { "defaults", new[] { "Standard", "Defaults" } },
            { "reset_done", new[] { "Standard geladen", "Defaults loaded" } },
            { "about", new[] { "Über den HD-Patch", "About the HD patch" } },
            { "motto", new[] { "„Balance ist alles.“", "\"Balance is everything.\"" } },
            { "btn_play", new[] { "SPIELEN", "PLAY" } },
            { "btn_close", new[] { "Schließen", "Close" } },
            { "pad_page", new[] { "Seite", "Page" } },
            { "pad_apply", new[] { "Übernehmen", "Apply" } },
            { "pad_close", new[] { "Schließen", "Close" } },
            { "pad_select", new[] { "Wählen", "Select" } },
            { "st_saved", new[] { "Einstellungen gespeichert", "Settings saved" } },
            { "st_running", new[] { "Ballance läuft bereits.", "Ballance is already running." } },
            { "st_found", new[] { "Spiel gefunden", "Game found" } },
            { "st_folder", new[] { "Spielordner:", "Game folder:" } },
            { "st_latest", new[] { "Version aktuell", "Up to date" } },

            // graphics
            { "gfx_display", new[] { "Bildschirm", "Display" } },
            { "gfx_display_item", new[] { "{0}:  {2} × {3}, {4} Hz{5}  ·  {1}", "{0}:  {2} × {3}, {4} Hz{5}  ·  {1}" } },
            { "gfx_primary", new[] { " (Haupt)", " (primary)" } },
            { "gfx_mode", new[] { "Anzeigemodus", "Display mode" } },
            { "gfx_mode_bl", new[] { "Randloses Vollbild", "Borderless fullscreen" } },
            { "gfx_mode_fs", new[] { "Exklusives Vollbild", "Exclusive fullscreen" } },
            { "gfx_mode_win", new[] { "Fenster", "Window" } },
            { "gfx_res", new[] { "Auflösung", "Resolution" } },
            { "gfx_res_native", new[] { "Nativ ({0} × {1})", "Native ({0} × {1})" } },
            { "gfx_aa", new[] { "Kantenglättung", "Anti-aliasing" } },
            { "gfx_off", new[] { "Aus", "Off" } },
            { "gfx_fps", new[] { "Bildrate", "Frame rate" } },
            { "gfx_fps_auto", new[] { "VSync · {0} Hz", "VSync · {0} Hz" } },
            { "gfx_fps_n", new[] { "{0} FPS", "{0} FPS" } },
            { "gfx_fps_off", new[] { "Unbegrenzt", "Unlimited" } },
            { "gfx_wide", new[] { "Breitbild", "Widescreen" } },

            // controller
            { "pad_use", new[] { "Controller-Support", "Controller support" } },
            { "pad_none", new[] { "Kein Controller verbunden.", "No controller connected." } },
            { "pad_xbox", new[] { "Xbox-Controller verbunden.", "Xbox controller connected." } },
            { "pad_sony", new[] { "PlayStation-Controller verbunden.", "PlayStation controller connected." } },
            { "pad_prompts", new[] { "Tastensymbole im Spiel", "Button prompts in the game" } },
            { "pad_analog", new[] { "Stufenlos rollen", "Stepless rolling" } },
            { "pad_freecam", new[] { "Freie Kamera", "Free camera" } },
            { "pad_invert", new[] { "Kamera-Neigung umkehren", "Invert camera tilt" } },
            { "pad_camspeed", new[] { "Kamera-Tempo", "Camera speed" } },
            { "act_freecam", new[] { "Kamera frei drehen und neigen", "Turn and tilt the camera" } },
            { "map_reset", new[] { "Standardbelegung", "Default layout" } },
            { "map_reset_act", new[] { "Zurücksetzen", "Reset" } },
            { "pad_r_stick", new[] { "Rechter Stick", "Right stick" } },
            { "pad_dead", new[] { "Stick-Totzone", "Stick dead zone" } },
            { "pad_l_stick", new[] { "Linker Stick / Steuerkreuz", "Left stick / D-pad" } },
            { "pad_r_stick_x", new[] { "Rechter Stick ← →", "Right stick ← →" } },
            { "pad_r_stick_y", new[] { "Rechter Stick ↑", "Right stick ↑" } },
            { "pad_shoulders", new[] { "LB / RB  ·  L1 / R1", "LB / RB  ·  L1 / R1" } },
            { "pad_triggers", new[] { "LT / RT  ·  L2 / R2", "LT / RT  ·  L2 / R2" } },
            { "pad_a", new[] { "A / Kreuz", "A / Cross" } },
            { "pad_b", new[] { "B / Kreis", "B / Circle" } },
            { "pad_x", new[] { "X / Quadrat", "X / Square" } },
            { "pad_y", new[] { "Y / Dreieck", "Y / Triangle" } },
            { "pad_start", new[] { "Start / Options", "Start / Options" } },
            { "pad_back", new[] { "View / Share", "View / Share" } },
            { "act_roll", new[] { "Kugel rollen · Menü", "Roll the ball · menus" } },
            { "act_cam", new[] { "Kamera drehen", "Rotate camera" } },
            { "act_lift", new[] { "Kamera anheben (halten)", "Raise camera (hold)" } },
            { "act_confirm", new[] { "Bestätigen", "Confirm" } },
            { "act_back", new[] { "Zurück", "Back" } },
            { "act_skip", new[] { "Einführung überspringen", "Skip tutorial" } },
            { "act_pause", new[] { "Pause-Menü", "Pause menu" } },
            { "act_reset", new[] { "Kugel neu setzen (R)", "Respawn the ball (R)" } },

            // game
            { "game_lang", new[] { "Spielsprache", "Game language" } },
            { "game_skip", new[] { "Intro überspringen", "Skip intro" } },
            { "game_fps", new[] { "FPS-Anzeige", "FPS counter" } },
            { "game_ui_lang", new[] { "Sprache des Launchers", "Launcher language" } },
            { "lang_auto", new[] { "Automatisch (Windows)", "Automatic (Windows)" } },

            // info
            { "on", new[] { "An", "On" } },
            { "off", new[] { "Aus", "Off" } },
            { "i_upd_auto", new[] { "Updates beim Start", "Check for updates at start" } },
            { "i_upd_row", new[] { "Updates", "Updates" } },
            { "i_upd_idle", new[] { "Version " + Version.Text, "Version " + Version.Text } },
            { "i_upd_checking", new[] { "Suche …", "Checking …" } },
            { "i_upd_latest", new[] { "Aktuell (v" + Version.Text + ")", "Up to date (v" + Version.Text + ")" } },
            { "i_upd_avail", new[] { "Update {0} verfügbar", "Update {0} available" } },
            { "i_upd_err", new[] { "Keine Verbindung – erneut", "No connection – retry" } },
            { "i_upd_downloading", new[] { "Lade …", "Downloading …" } },
            { "btn_check_upd", new[] { "Jetzt suchen", "Check now" } },
            { "btn_install_upd", new[] { "{0} installieren", "Install {0}" } },
            { "btn_open_rel", new[] { "Seite öffnen", "Open page" } },
            { "upd_confirm", new[] { "Version {0} installieren?\nDer Launcher schließt sich dafür und öffnet sich danach wieder.", "Install version {0}?\nThe launcher closes for this and opens again afterwards." } },
            { "upd_noasset", new[] { "Das Release enthält kein Setup.", "The release has no setup file." } },
            { "upd_nosha", new[] { "Das Release enthält keine Prüfsumme – Update abgebrochen.", "The release has no checksum – update cancelled." } },
            { "upd_badsha", new[] { "Die Prüfsumme des Downloads stimmt nicht – Update abgebrochen.", "The download's checksum does not match – update cancelled." } },
            { "s_sounds", new[] { "Menütöne", "Menu sounds" } },
            { "info_folder", new[] { "Spielordner öffnen", "Open game folder" } },
            { "act_open", new[] { "Öffnen", "Open" } },
            { "info_uninstall", new[] { "HD-Patch entfernen", "Remove HD patch" } },
            { "act_uninstall", new[] { "Entfernen …", "Remove …" } },
            { "i_patch", new[] { "Ballance HD " + Version.Text + " von BockwurstWilly  ·  Lizenz: PolyForm Noncommercial 1.0.0",
                                 "Ballance HD " + Version.Text + " by BockwurstWilly  ·  Licence: PolyForm Noncommercial 1.0.0" } },
            { "i_thirdparty", new[] { "BallancePlayer " + Version.BallancePlayer + " von doyaGu (MIT)  ·  Tastensymbole im Spiel: Arks (CC BY 4.0)",
                                      "BallancePlayer " + Version.BallancePlayer + " by doyaGu (MIT)  ·  In-game button glyphs: Arks (CC BY 4.0)" } },

            // setup
            { "su_title", new[] { "Ballance – HD-Patch Setup", "Ballance – HD Patch Setup" } },
            { "su_page", new[] { "Setup", "Setup" } },
            { "su_log", new[] { "Protokoll", "Log" } },
            { "su_log_empty", new[] { "Noch keine Einträge.", "Nothing yet." } },
            { "su_dir", new[] { "Spielordner", "Game folder" } },
            { "su_change", new[] { "Ändern …", "Change …" } },
            { "su_browse_desc", new[] { "Ordner von Ballance wählen (enthält base.cmo und den Ordner Bin)", "Choose the Ballance folder (contains base.cmo and the Bin folder)" } },
            { "su_desktop", new[] { "Verknüpfung auf dem Desktop", "Desktop shortcut" } },
            { "su_startmenu", new[] { "Einträge im Startmenü", "Start menu entries" } },
            { "su_bonus", new[] { "Bonus-Level 13 „SuDu“", "Bonus level 13 \"SuDu\"" } },
            { "su_bonus_note", new[] { "Das offizielle Zusatzlevel von 2004 (2,2 MB) wird aus dem Internet Archive geladen.", "The official add-on level from 2004 (2.2 MB) is downloaded from the Internet Archive." } },
            { "su_install", new[] { "Installieren", "Install" } },
            { "su_update", new[] { "Aktualisieren", "Update" } },
            { "su_uninstall", new[] { "Entfernen", "Remove" } },
            { "btn_uninstall", new[] { "HD-Patch entfernen …", "Remove HD patch …" } },
            { "su_title_done", new[] { "Fertig", "Done" } },
            { "su_title_removed", new[] { "Entfernt", "Removed" } },
            { "su_title_failed", new[] { "Fehlgeschlagen", "Failed" } },
            { "su_done_install", new[] { "HD-Patch {0} ist installiert.", "HD patch {0} is installed." } },
            { "su_done_update", new[] { "Aktualisiert auf {0}.", "Updated to {0}." } },
            { "su_done_play", new[] { "Starte Ballance ab jetzt über „Ballance - HD Launcher“.", "From now on, start Ballance with \"Ballance - HD Launcher\"." } },
            { "su_open_launcher", new[] { "LAUNCHER ÖFFNEN", "OPEN LAUNCHER" } },
            { "su_back", new[] { "ZURÜCK", "BACK" } },
            { "su_st_nogame", new[] { "Kein Ballance-Ordner gefunden", "No Ballance folder found" } },
            { "su_st_invalid", new[] { "Kein vollständiges Ballance in", "No complete Ballance in" } },
            { "su_st_same", new[] { "HD-Patch {0} installiert", "HD patch {0} installed" } },
            { "su_st_update", new[] { "HD-Patch {0} installiert → Update auf {1}", "HD patch {0} installed → update to {1}" } },
            { "su_step_check", new[] { "Prüfe Spielordner …", "Checking the game folder …" } },
            { "su_step_backup", new[] { "Sichere Originaldateien …", "Backing up original files …" } },
            { "su_step_files", new[] { "Kopiere Dateien …", "Copying files …" } },
            { "su_step_bonus", new[] { "Lade Bonus-Level 13 …", "Downloading bonus level 13 …" } },
            { "su_step_font", new[] { "Erzeuge die Schrift für das Spiel …", "Building the in-game font …" } },
            { "su_step_settings", new[] { "Stelle die Grafik ein …", "Setting up the graphics …" } },
            { "su_step_shortcuts", new[] { "Lege Verknüpfungen an …", "Creating shortcuts …" } },
            { "su_step_remove", new[] { "Entferne den HD-Patch …", "Removing the HD patch …" } },
            { "su_step_restore", new[] { "Lege die Originaldateien zurück …", "Restoring the original files …" } },
            { "su_step_done", new[] { "Fertig", "Done" } },
            { "su_success", new[] { "Der HD-Patch ist installiert.\n\nStarte Ballance ab jetzt über „Ballance - HD Launcher“.", "The HD patch is installed.\n\nFrom now on, start Ballance with \"Ballance - HD Launcher\"." } },
            { "su_uninstall_confirm", new[] { "HD-Patch entfernen und die Originaldateien wiederherstellen?\nSpielstände bleiben erhalten.", "Remove the HD patch and restore the original files?\nSave games are kept." } },
            { "su_removed", new[] { "Der HD-Patch wurde entfernt.", "The HD patch has been removed." } },
            { "lnk_uninstall", new[] { "Ballance – HD-Patch entfernen", "Ballance - Remove HD Patch" } },

            // install log
            { "log_backup", new[] { "Originaldateien gesichert: {0}", "Original files backed up: {0}" } },
            { "log_update", new[] { "Aktualisierung – Sicherung und Einstellungen bleiben.", "Update – backup and settings are kept." } },
            { "log_copy", new[] { "kopiert: {0}", "copied: {0}" } },
            { "log_keep", new[] { "behalten: {0}", "kept: {0}" } },
            { "log_aside", new[] { "deaktiviert: {0} (dgVoodoo – stört die Darstellung)", "disabled: {0} (dgVoodoo – breaks rendering)" } },
            { "log_settings", new[] { "Grafik eingestellt: {0} × {1}, {2} Hz mit VSync, randlos", "Graphics set: {0} × {1}, {2} Hz with vsync, borderless" } },
            { "log_shortcuts", new[] { "Verknüpfungen angelegt.", "Shortcuts created." } },
            { "log_done", new[] { "Fertig.", "Done." } },
            { "log_bonus_load", new[] { "Lade Bonus-Level 13 von web.archive.org …", "Downloading bonus level 13 from web.archive.org …" } },
            { "log_bonus_done", new[] { "Bonus-Level 13 installiert.", "Bonus level 13 installed." } },
            { "log_bonus_fail", new[] { "Bonus-Level 13 konnte nicht geladen werden ({0}). Alles andere ist installiert; das Setup kann es später nachholen.", "Bonus level 13 could not be downloaded ({0}). Everything else is installed; run the setup again later to add it." } },
            { "log_bonus_own", new[] { "Bonus-Level 13 ist bereits vorhanden (selbst installiert) – bleibt unverändert.", "Bonus level 13 is already present (installed by hand) – left as it is." } },
            { "log_restore", new[] { "wiederhergestellt: {0}", "restored: {0}" } },
            { "log_delete", new[] { "entfernt: {0}", "removed: {0}" } },
            { "log_leftover", new[] { "Ordner {0} konnte nicht gelöscht werden: {1}", "Could not delete folder {0}: {1}" } },
            { "log_uninstalled", new[] { "HD-Patch entfernt.", "HD patch removed." } },

            // errors
            { "err_nogame", new[] { "Ballance wurde nicht gefunden. Bitte den Spielordner wählen.", "Ballance was not found. Please choose the game folder." } },
            { "err_running", new[] { "Ballance läuft gerade – bitte zuerst beenden.", "Ballance is running – please quit it first." } },
            { "err_check", new[] { "Der Ordner enthält kein vollständiges Ballance:", "The folder does not contain a complete Ballance:" } },
            { "err_nobackup", new[] { "Der HD-Patch ist in diesem Ordner nicht installiert.", "The HD patch is not installed in this folder." } },
            { "err_nowrite", new[] { "Keine Schreibrechte für {0}.", "No write access to {0}." } },
            { "err_notinstalled", new[] { "Der HD-Patch ist nicht (vollständig) installiert. Bitte das Setup erneut ausführen.", "The HD patch is not (completely) installed. Please run the setup again." } },
            { "err_launcher_running", new[] { "Bitte schließe zuerst den HD Launcher.", "Please close the HD Launcher first." } },
            { "err_start", new[] { "Ballance konnte nicht gestartet werden:\n{0}", "Could not start Ballance:\n{0}" } },
        };
    }
}
