using System.Windows;
using System.Windows.Media;

namespace WordGlow;

/// <summary>Little one-colour pictures for words that name something, drawn from the emoji font that comes with Windows.</summary>
static class Pictures
{
    const string Album = """
        ♥ love loves loved lover lovers loving heart hearts amor corazón corazon dil pyaar pyar ishq mohabbat दिल प्यार इश्क इश्क़ मोहब्बत
        💕 baby babe darling sweetheart
        💔 break breaks breaking broke broken heartbreak heartbroken
        💋 kiss kisses kissed kissing beso besos
        👄 lips lip mouth
        👀 see sees seeing seen look looks looking looked watch watching watched
        👁 eye eyes ojos aankhen आँखें आंखें आँखों आंखों
        👂 hear hears hearing heard listen listening
        🧠 mind minds brain remember memory memories
        💭 think thinks thinking thought thoughts dream dreams dreaming dreamed wonder imagine sueño sueños sapna sapne khwab सपना सपने ख्वाब ख़्वाब
        💬 say says said saying tell tells telling told talk talks talking speak speaking word words
        🤫 quiet silence silent hush whisper whispers whispering secret secrets shh
        😊 smile smiles smiling happy happiness joy
        😂 laugh laughs laughing laughter funny joke
        😢 cry cries crying cried tear tears sad sadness
        😠 angry anger rage hate mad
        😱 afraid scared fear fears scream screaming
        😴 sleep sleeping asleep tired
        🤥 lie lies liar lying lied
        🤪 crazy insane wild
        😎 cool
        😈 devil demon demons evil hell sins
        😇 angel angels heaven halo
        👻 ghost ghosts haunt haunted
        💀 dead death die dies died dying kill killed killing killer grave
        👽 alien aliens
        🤡 clown fool fools
        🤖 robot robots machine
        👑 king queen crown royal throne reina rey
        👩 woman women lady ladies mama mother mom
        👨 man men father dad daddy mister
        👧 girl girls chica
        👦 boy boys
        👶 child children kid kids born
        👤 someone somebody stranger nobody alone lonely
        👥 people everybody everyone friend friends together crowd
        🦸 hero heroes superman
        💪 strong stronger strength
        ✋ hand hands touch mano manos
        🫂 hold holding held hug hugs
        🤝 promise promises
        👋 hello bye goodbye goodbyes adiós adios hola
        🙏 pray prayer prayers praying god lord jesus faith believe hallelujah amen please khuda खुदा ख़ुदा
        👊 punch hit fist
        👣 step steps footsteps feet follow following
        🏃 run runs running ran runaway chase chasing
        🚶 walk walks walking walked
        🕺 dance dances dancing danced dancer dancefloor baila bailar bailando disco
        🏊 swim swimming
        🔥 fire fires burn burns burning burned flame flames hot heat fuego aag आग
        💡 light lights lit bright brighter
        🕯 candle candles
        🏮 lantern lanterns
        ✨ shine shines shining shiny glow glowing glitter sparkle magic magical
        ⭐ star stars starlight estrella estrellas sitara taare तारे सितारे 星
        🌙 moon moonlight night nights tonight luna noche raat chaand chand रात रातें चाँद चांद 月 夜
        ☀ sun sunshine sunlight sunny summer sol
        🌅 morning sunrise dawn subah सुबह
        🌇 sunset evening
        ☁ cloud clouds sky skies cielo aasman आसमान 空
        🌧 rain rains raining rainy barish baarish lluvia बारिश 雨
        ⚡ lightning thunder storm storms electric energy power
        💨 wind winds breeze breath breathe breathing blow blowing air
        ❄ snow cold winter freeze freezing frozen 雪
        🧊 ice icy
        🌈 rainbow rainbows color colors colour colours
        🌊 ocean sea wave waves tide drown drowning samundar समंदर 海
        💧 water drop drops river rivers paani पानी
        🌍 world earth mundo duniya दुनिया
        🪐 space planet universe galaxy
        🚀 rocket
        🏔 mountain mountains hill hills climb climbing
        🏝 island paradise beach
        🌵 desert
        🌳 tree trees forest woods
        🍂 fall falls falling fell leaf leaves autumn
        🌱 grow grows growing grew seed seeds
        🌹 rose roses
        🌸 flower flowers bloom blossom garden phool फूल 花
        🦋 butterfly butterflies
        🕊 free freedom peace dove
        🐦 bird birds
        🪽 wing wings fly flies flying flew
        🐺 wolf wolves
        🦁 lion lions
        🐯 tiger tigers
        🐻 bears
        🐶 dog dogs
        🐱 cat cats
        🐎 horse horses
        🐍 snake snakes
        🐝 bee bees
        🦄 unicorn
        🐢 slow slowly
        🏠 home house homes casa ghar घर
        🏙 city cities town downtown ciudad
        🛣 road roads street streets highway
        🌉 bridge
        🏰 castle
        ⛪ church
        🏨 hotel motel
        🏫 school
        🚪 door doors
        🪟 window windows
        🛏 bed
        🪞 mirror mirrors reflection
        🔑 key keys
        🔒 lock locked
        ⛓ chain chains
        🧭 lost
        🗺 map
        🚗 car cars drive drives driving drove ride riding
        🏍 motorcycle
        🚲 bike
        🚂 train trains
        ✈ plane airplane
        ⛵ boat sail sailing
        🚢 ship ships
        ⚓ anchor
        🧳 leave leaving suitcase travel
        📞 phone phones call calls calling called telephone
        📱 text texting texted
        ✉ letter letters mail
        ✏ write writing wrote written draw
        📖 book books story stories read page pages
        📄 paper
        🖼 picture pictures
        📷 photo photos photograph camera
        🎬 movie movies scene
        🎞 film reel
        📺 tv television
        📻 radio
        🎵 music song songs melody tune canción cancion gaana गाना 歌
        🎤 sing sings singing sung singer voice voices mic
        🔊 loud louder noise sound sounds
        🔔 bell bells ringing
        🎸 guitar guitars
        🥁 drum drums beat beats
        🎹 piano
        🎉 party parties celebrate celebration fiesta
        🎂 birthday cake
        🎁 gift gifts surprise
        🎈 balloon balloons
        🍷 wine drink drinks drinking drunk
        🍺 beer
        🍸 bar cocktail
        🥃 whiskey whisky
        🍾 champagne bottle bottles
        ☕ coffee tea cup
        🚬 smoke smoking cigarette cigarettes
        💊 pill pills drug drugs medicine
        🧪 poison
        💵 money cash dollar dollars pay paid rich dinero paisa
        🪙 gold golden coin coins
        💎 diamond diamonds jewel jewels
        💍 ring rings marry married wedding
        🏆 win wins winner winning won champion champions
        🎮 game games play plays playing played player
        🎲 dice luck lucky bet chance gamble
        🎯 target aim
        🔫 gun guns shoot shooting shot
        🔪 knife knives cut cuts
        ⚔ sword swords war battle fight fighting fought
        💣 bomb bombs explode
        💥 crash crashed boom bang
        🩸 blood bleed bleeding
        🦴 bone bones
        🍬 candy sweet sweeter sugar
        🍯 honey
        🍒 cherry cherries
        🍓 strawberry strawberries
        🍎 apple
        🍑 peach peaches
        🍋 lemon lemonade
        🍽 eat eating hungry dinner
        👟 shoe shoes sneakers
        👠 heels
        👗 dress
        👖 jeans
        👕 shirt
        🕶 sunglasses shades
        💄 lipstick makeup
        🛑 stop stops stopped
        ♾ forever always eternal endless infinite infinity
        🏎 fast faster speed race racing
        🎭 fake mask drama pretend
        🧲 magnet
        🧩 puzzle
        🚨 danger police warning emergency
        💯 hundred
        🌀 dizzy spin spinning
        🏹 arrow arrows
        ⏳ wait waits waiting waited patience
        🕒 time times clock minute minutes hour hours moment moments second seconds late
        ⏰ wake woke awake alarm
        📅 today tomorrow yesterday week weekend month year years
        """;

    static readonly GlyphTypeface? Font = new Typeface("Segoe UI Emoji").TryGetGlyphTypeface(out var font) ? font : null;

    /// <summary>Each word in the album, and the character that pictures it.</summary>
    internal static readonly IReadOnlyDictionary<string, int> Of = Album.Split('\n', StringSplitOptions.TrimEntries)
        .SelectMany(row => row.Split(' ')[1..].Select(word => (Word: word, Picture: char.ConvertToUtf32(row, 0))))
        .ToDictionary(entry => entry.Word, entry => entry.Picture, StringComparer.OrdinalIgnoreCase);

    /// <summary>A word's picture at this size, with its middle at (0, 0). Null when it has none, or this version of Windows lacks it.</summary>
    internal static Geometry? Draw(string word, double size)
    {
        if (Font is null || !Of.TryGetValue(word, out int picture) || !Font.CharacterToGlyphMap.TryGetValue(picture, out ushort glyph)) return null;
        var shape = Font.GetGlyphOutline(glyph, size, size).Clone();
        var ink = shape.Bounds;
        if (ink.IsEmpty) return null;
        shape.Transform = new TranslateTransform(-ink.X - ink.Width / 2, -ink.Y - ink.Height / 2);
        return shape;
    }
}
