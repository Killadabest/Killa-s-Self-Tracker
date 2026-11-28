using System;
using System.Globalization;
using System.IO;

namespace KillaSelfTracker
{
    public sealed class StyleEntry
    {
        public string Title { get; set; } = "KillaSelfTracker";
        public string Description { get; set; } = "{name}";
        public string Footer { get; set; } = "Killa's S-Tracker";
        public int Color { get; set; } = 0x5865F2;
    }

    public sealed class StyleSheet
    {
        private static readonly string CommentOpen = "/" + "*";
        private static readonly string CommentClose = "*" + "/";

        public static readonly string DefaultText = string.Join("\n",
            CommentOpen,
            " Killa's S-Tracker style file",
            " ",
            " Edit title, description, color, and footer for each section.",
            " Sections: game-enter, room-join, room-leave.",
            " Placeholders: {name} {color} {room} {map} {gamemode} {region} {players} {time}",
            " Color accepts CSS hex like #5865F2 or a decimal number.",
            " Put the Discord webhook URL in webhook.txt in this folder.",
            CommentClose,
            "",
            "game-enter {",
            "  title: \"Game Enter\";",
            "  description: \"{name} entered the game\";",
            "  color: \"#5865F2\";",
            "  footer: \"Killa's S-Tracker\";",
            "}",
            "",
            "room-join {",
            "  title: \"Room Join\";",
            "  description: \"{name} joined {room}\";",
            "  color: \"#23A55A\";",
            "  footer: \"{time}\";",
            "}",
            "",
            "room-leave {",
            "  title: \"Room Leave\";",
            "  description: \"{name} left {room}\";",
            "  color: \"#F23F43\";",
            "  footer: \"{time}\";",
            "}");

        public StyleEntry GameEnter { get; } = new StyleEntry();
        public StyleEntry RoomJoin { get; } = new StyleEntry
        {
            Title = "Room Join",
            Description = "{name} joined {room}",
            Color = 0x23A55A,
            Footer = "{time}"
        };
        public StyleEntry RoomLeave { get; } = new StyleEntry
        {
            Title = "Room Leave",
            Description = "{name} left {room}",
            Color = 0xF23F43,
            Footer = "{time}"
        };

        public StyleEntry Get(string section)
        {
            string key = (section ?? string.Empty).Trim().ToLowerInvariant();
            if (key == "room-join")
                return RoomJoin;
            if (key == "room-leave")
                return RoomLeave;
            return GameEnter;
        }

        public static StyleSheet Load(string path)
        {
            StyleSheet sheet = new StyleSheet();
            if (!File.Exists(path))
                return sheet;

            string section = string.Empty;
            bool inComment = false;
            string[] lines = File.ReadAllLines(path);

            foreach (string raw in lines)
            {
                string line = StripComments(raw, ref inComment);
                string text = line.Trim();
                if (text.Length == 0)
                    continue;

                if (text.EndsWith("{", StringComparison.Ordinal))
                {
                    section = text.Substring(0, text.Length - 1).Trim().ToLowerInvariant();
                    continue;
                }

                if (text.StartsWith("}", StringComparison.Ordinal))
                {
                    section = string.Empty;
                    continue;
                }

                if (section != "game-enter" && section != "room-join" && section != "room-leave")
                    continue;

                int colon = text.IndexOf(':');
                if (colon < 0)
                    continue;

                string key = text.Substring(0, colon).Trim().ToLowerInvariant();
                string value = text.Substring(colon + 1).Trim();
                if (value.EndsWith(";", StringComparison.Ordinal))
                    value = value.Substring(0, value.Length - 1);
                value = value.Trim();
                if (value.Length >= 2 && value[0] == '"' && value[value.Length - 1] == '"')
                    value = value.Substring(1, value.Length - 2);

                StyleEntry entry = sheet.Get(section);
                if (key == "title")
                    entry.Title = value;
                else if (key == "description")
                    entry.Description = value;
                else if (key == "footer")
                    entry.Footer = value;
                else if (key == "color")
                    entry.Color = ParseColor(value, entry.Color);
            }

            return sheet;
        }

        private static string StripComments(string line, ref bool inComment)
        {
            string value = line;
            if (inComment)
            {
                int close = value.IndexOf(CommentClose, StringComparison.Ordinal);
                if (close < 0)
                    return string.Empty;
                value = value.Substring(close + 2);
                inComment = false;
            }

            while (true)
            {
                int open = value.IndexOf(CommentOpen, StringComparison.Ordinal);
                if (open < 0)
                    return value;

                int close = value.IndexOf(CommentClose, open + 2, StringComparison.Ordinal);
                if (close < 0)
                {
                    value = value.Substring(0, open);
                    inComment = true;
                    return value;
                }

                value = value.Substring(0, open) + value.Substring(close + 2);
            }
        }

        private static int ParseColor(string value, int fallback)
        {
            string text = value.Trim();
            bool hex = text.StartsWith("#", StringComparison.Ordinal);
            if (hex)
                text = text.Substring(1);

            if (hex && text.Length == 6 &&
                int.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int parsedHex))
                return parsedHex;

            if (!hex && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedDecimal))
                return parsedDecimal;

            return fallback;
        }
    }
}
