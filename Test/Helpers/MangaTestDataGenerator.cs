using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Bogus;
using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Models;

namespace Test.Helpers
{
    /// <summary>
    /// Provides methods to generate realistic test data for manga and related entities using Bogus
    /// </summary>
    public class MangaTestDataGenerator
    {
        private readonly Faker<Manga> _mangaFaker;
        private readonly Faker<Author> _authorFaker;
        private readonly Faker<Artist> _artistFaker;
        private readonly Faker<Tag> _tagFaker;
        private readonly Faker<Series> _seriesFaker;
        private readonly Faker<Event> _eventFaker;
        private readonly Faker<MangaReaderAPI.Data.Models.Group> _groupFaker;
        private readonly Faker<Magazine> _magazineFaker;
        private readonly Faker _faker;
        public Faker Faker => _faker;

        // Lists of realistic manga-related data
        private readonly List<string> _sampleCircles =
        [
            "Circle Name", "Famous Circle", "サークル名", "Studio★☆", "Melonbooks", "Toranoana",
            "Irodori Comics", "Ichijinsha", "Hakusensha", "Shueisha", "Kodansha", "Kadokawa",
            "Wanimagazine", "Core Magazine", "Fakku", "Irodori Aqua", "Ichijinsha Comic", "Fakku Books"
        ];

        private readonly List<string> _sampleArtists =
        [
            "Artist Name", "Well Known Artist", "作家名", "Artist-Name!", "LINDA", "Yom",
            "Pochi", "Asanagi", "Napata", "Homunculus", "Shindol", "Mizuryu Kei",
            "Ishimura", "Takeda Hiromitsu", "Bosshi", "Fue", "Jorori", "Miyabi", "Hamashima Shigeo"
        ];

        private readonly List<string> _sampleEvents =
        [
            "C100", "C101", "C102", "C103", "C104", "C105", "C99", "C98", "C97", "C96",
            "Comiket 100", "Comiket 99", "Comic1☆20", "Comic1☆19", "COMIC1", "Comitia", "Reitaisai"
        ];

        private readonly List<string> _seriesNames =
        [
            "Series Name", "Popular Series", "シリーズ名", "Fate/Grand Order", "Azur Lane",
            "Kantai Collection", "Touhou Project", "Idolmaster", "Granblue Fantasy",
            "Arknights", "Genshin Impact", "Blue Archive", "Hololive", "Nijisanji",
            "Fate/Stay Night", "Fate/Zero", "Fate/Extra", "Fate/Apocrypha"
        ];

        private readonly List<string> _mangaTitles =
        [
            "Title Example", "Amazing Manga Title", "日本語タイトル", "Special Characters & Symbols Manga",
            "Multiple Artists Manga", "Nested Brackets Manga", "Complex Title With Spaces",
            "Summer Memories", "Winter Dreams", "Spring Blossoms", "Autumn Leaves",
            "Midnight Rendezvous", "Daybreak Encounter", "Twilight Meeting", "Dawn of Love",
            "Secret Garden", "Hidden Paradise", "Forbidden Fruit", "Temptation's Edge",
            "The Silent Voice", "Your Name", "Attack on Titan", "One Piece", "Naruto", "Bleach",
            "My Hero Academia", "Demon Slayer", "Jujutsu Kaisen", "Chainsaw Man", "Spy x Family",
            "Tokyo Ghoul", "Death Note", "Fullmetal Alchemist", "Hunter x Hunter", "Dragon Ball",
            "One Punch Man", "Berserk", "Vagabond", "Vinland Saga", "Kingdom", "Monster",
            "Made in Abyss", "The Promised Neverland", "Haikyuu!!", "Slam Dunk", "Blue Lock",
            "Yuri on Ice", "Given", "Bloom Into You", "Citrus", "Horimiya", "Kaguya-sama: Love is War",
            "Wotakoi", "Fruits Basket", "Nana", "Paradise Kiss", "Ouran High School Host Club",
            "Maid-sama!", "Skip Beat!", "Nodame Cantabile", "Chihayafuru", "March Comes in Like a Lion",
            "Your Lie in April", "Violet Evergarden", "A Silent Voice", "I Want to Eat Your Pancreas",
            "Garden of Words", "5 Centimeters per Second", "Weathering With You", "Suzume no Tojimari",
            "The Girl Who Leapt Through Time", "Summer Wars", "Wolf Children", "Mirai",
            "Belle", "Promare", "FLCL", "Gurren Lagann", "Kill la Kill", "Neon Genesis Evangelion",
            "Cowboy Bebop", "Samurai Champloo", "Space Dandy", "Trigun", "Black Lagoon",
            "Ghost in the Shell", "Akira", "Perfect Blue", "Paprika", "Millennium Actress",
            "Tokyo Godfathers", "Paranoia Agent", "Serial Experiments Lain", "Texhnolyze",
            "Ergo Proxy", "Psycho-Pass", "ID: Invaded", "91 Days", "Baccano!", "Durarara!!",
            "Bungo Stray Dogs", "Banana Fish", "Given", "No. 6", "Yuri!!! on Ice",
            "Free!", "Haikyu!!", "Kuroko's Basketball", "Ace of Diamond", "Major",
            "Hajime no Ippo", "Megalo Box", "Ping Pong the Animation", "Run with the Wind",
            "Welcome to the Ballroom", "Princess Jellyfish", "Paradise Kiss", "Nana",
            "Honey and Clover", "Kids on the Slope", "Beck", "Carole & Tuesday",
            "Nodame Cantabile", "Your Lie in April", "Hibike! Euphonium", "K-On!",
            "Love Live!", "BanG Dream!", "Show By Rock!!", "Zombieland Saga",
            "Vivy: Fluorite Eye's Song", "Macross", "AKB0048", "Idolish7", "Uta no Prince-sama",
            "Mermaid Melody", "Full Moon wo Sagashite", "Shugo Chara!", "Cardcaptor Sakura",
            "Sailor Moon", "Madoka Magica", "Revolutionary Girl Utena", "Princess Tutu",
            "Yona of the Dawn", "Snow White with the Red Hair", "The Ancient Magus' Bride",
            "Spice and Wolf", "Maoyu", "Log Horizon", "Overlord", "Sword Art Online",
            "That Time I Got Reincarnated as a Slime", "Re:Zero", "Konosuba", "Mushoku Tensei",
            "Ascendance of a Bookworm", "My Next Life as a Villainess", "Kuma Kuma Kuma Bear",
            "By the Grace of the Gods", "So I'm a Spider, So What?", "The Rising of the Shield Hero",
            "Goblin Slayer", "Grimgar of Fantasy and Ash", "Is It Wrong to Try to Pick Up Girls in a Dungeon?",
            "Danmachi", "No Game No Life", "Problem Children Are Coming from Another World, Aren't They?",
            "Mondaiji-tachi", "The Melancholy of Haruhi Suzumiya", "Lucky Star", "Azumanga Daioh",
            "Nichijou", "Daily Lives of High School Boys", "Asobi Asobase", "Grand Blue",
            "Hinamatsuri", "Kaguya-sama: Love is War", "Teasing Master Takagi-san", "Don't Toy With Me, Miss Nagatoro",
            "Uzaki-chan Wants to Hang Out!", "My Dress-Up Darling", "Rent-A-Girlfriend", "Quintessential Quintuplets",
            "We Never Learn", "Nisekoi", "Toradora!", "Golden Time", "Pet Girl of Sakurasou",
            "Rascal Does Not Dream of Bunny Girl Senpai", "Oregairu", "Classroom of the Elite",
            "Hyouka", "Kokoro Connect", "Chuunibyou", "Love, Chunibyo & Other Delusions",
            "Clannad", "Kanon", "Air", "Angel Beats!", "Charlotte", "Little Busters!",
            "Rewrite", "Summer Pockets", "Steins;Gate", "Chaos;Child", "Robotics;Notes",
            "Science Fell in Love, So I Tried to Prove It", "Dr. Stone", "Cells at Work!",
            "Heaven's Design Team", "The Disastrous Life of Saiki K.", "Mob Psycho 100",
            "Noragami", "Blue Exorcist", "D.Gray-man", "Soul Eater", "Fire Force",
            "Black Clover", "Fairy Tail", "Edens Zero", "Rave Master", "Magi",
            "The Seven Deadly Sins", "Record of Ragnarok", "Shuumatsu no Valkyrie",
            "Dororo", "Inuyasha", "Ranma 1/2", "Urusei Yatsura", "Maison Ikkoku",
            "Kimagure Orange Road", "Touch", "Cross Game", "Mix", "H2",
            "Adachi Mitsuru", "Rumiko Takahashi", "CLAMP", "Naoki Urasawa", "Junji Ito",
            "Inio Asano", "Shuzo Oshimi", "Naoki Yamamoto", "Taiyo Matsumoto", "Usamaru Furuya"
        ];

        private readonly List<string> _commonTags =
        [
            "Tag1", "Tag2", "Tag3", "Tag4", "タグ1", "タグ2", "full color", "uncensored",
            "english", "translated", "schoolgirl", "maid", "nurse", "teacher", "office lady",
            "swimsuit", "bikini", "lingerie", "stockings", "pantyhose", "glasses", "kemonomimi",
            "catgirl", "bunny girl", "fox girl", "dog girl", "monster girl", "elf", "dark elf",
            "vanilla", "romance", "sole female", "sole male", "group", "harem", "yuri", "yaoi"
        ];
        private static readonly string[] _items = [".cbz", ".zip", ".rar", ".cbr"];

        public MangaTestDataGenerator()
        {
            _faker = new Faker();

            // Initialize manga faker with realistic properties
            _mangaFaker = new Faker<Manga>()
                .RuleFor(m => m.Title, f => f.PickRandom(_mangaTitles))
                .RuleFor(m => m.FilePath, f => GenerateRealisticFilePath(f))
                .RuleFor(m => m.FileHash, f => f.Random.Hash())
                .RuleFor(m => m.TotalPages, f => f.Random.Int(10, 500))
                .RuleFor(m => m.Status, f => f.PickRandom("Ongoing", "Completed", "Hiatus", "Dropped", "Cancelled", "On Hold"))
                .RuleFor(m => m.Rating, f => f.Random.Int(1, 10))
                .RuleFor(m => m.DateAdded, f => f.Date.Past(5).ToUniversalTime())
                .RuleFor(m => m.Description, f => f.Lorem.Paragraphs(f.Random.Int(1, 3)))
                .RuleFor(m => m.Language, f => f.PickRandom("English", "Japanese", "Korean", "Chinese", "Spanish", "French", "German"))
                .RuleFor(m => m.Publisher, f => f.Company.CompanyName())
                .RuleFor(m => m.PublishedOn, f => f.Date.Past(20).ToUniversalTime())
                .RuleFor(m => m.Source, f => f.PickRandom("MangaDex", "MangaPlus", "Viz", "Webtoon", "Crunchyroll", "ComiXology"))
                .RuleFor(m => m.SourceUrl, f => f.Internet.Url())
                .RuleFor(m => m.URL, f => f.Internet.Url())
                .RuleFor(m => m.ThumbnailPath, f => $"/thumbnails/{f.Random.Guid()}.jpg")
                .RuleFor(m => m.Characters, f => f.Make(f.Random.Int(1, 10), () => f.Name.FullName()))
                .RuleFor(m => m.Locations, f => f.Make(f.Random.Int(1, 5), () => f.Address.City()))
                .RuleFor(m => m.ViewCount, f => f.Random.Int(0, 100000))
                .RuleFor(m => m.SearchCount, f => f.Random.Int(0, 50000))
                .RuleFor(m => m.LastViewed, f => f.Date.Recent(30).ToUniversalTime())
                .RuleFor(m => m.LastSearched, f => f.Date.Recent(30).ToUniversalTime())
                .RuleFor(m => m.CreatedAt, f => DateTime.UtcNow)
                .RuleFor(m => m.LastModified, f => DateTime.UtcNow)
                // Initialize empty collections for relationships
                .RuleFor(m => m.MangaTags, f => [])
                .RuleFor(m => m.MangaAuthors, f => [])
                .RuleFor(m => m.MangaArtists, f => [])
                .RuleFor(m => m.MangaSeries, f => [])
                .RuleFor(m => m.MangaEvents, f => [])
                .RuleFor(m => m.MangaGroups, f => [])
                .RuleFor(m => m.MangaMagazines, f => [])
                .RuleFor(m => m.MangaPages, f => []);

            // Initialize author faker with realistic properties
            _authorFaker = new Faker<Author>()
                .RuleFor(a => a.Name, f => f.PickRandom(_sampleArtists))
                .RuleFor(a => a.Description, f => f.Lorem.Paragraph());

            // Initialize artist faker with realistic properties
            _artistFaker = new Faker<Artist>()
                .RuleFor(a => a.Name, f => f.PickRandom(_sampleArtists))
                .RuleFor(a => a.Description, f => f.Lorem.Paragraph());

            // Initialize tag faker with realistic properties
            _tagFaker = new Faker<Tag>()
                .RuleFor(t => t.TagName, f => f.PickRandom(_commonTags))
                .RuleFor(t => t.Description, f => f.Lorem.Sentence())
                .RuleFor(t => t.Prefix, f => f.Random.Bool() ? f.PickRandom("genre", "theme", "format", "content") : null);

            // Initialize series faker with realistic properties
            _seriesFaker = new Faker<Series>()
                .RuleFor(s => s.Name, f => f.PickRandom(_seriesNames));

            // Initialize event faker with realistic properties
            _eventFaker = new Faker<Event>()
                .RuleFor(e => e.Name, f => f.PickRandom(_sampleEvents))
                .RuleFor(e => e.Description, f => f.Lorem.Paragraph());

            // Initialize group faker with realistic properties
            _groupFaker = new Faker<MangaReaderAPI.Data.Models.Group>()
                .RuleFor(g => g.Name, f => f.PickRandom(_sampleCircles));

            // Initialize magazine faker with realistic properties
            _magazineFaker = new Faker<Magazine>()
                .RuleFor(m => m.Name, f => f.Commerce.ProductName())
                .RuleFor(m => m.Description, f => f.Lorem.Paragraph());
        }

        /// <summary>
        /// Generates a realistic filename for testing purposes without creating a full Manga entity
        /// </summary>
        public string GenerateRealisticFilename()
        {
            return GenerateRealisticFilePath(_faker);
        }

        /// <summary>
        /// Generates a realistic sample-style filepath
        /// </summary>
        private string GenerateRealisticFilePath(Faker f)
        {
            string event_ = f.Random.Bool(0.7f) ? $"({f.PickRandom(_sampleEvents)}) " : "";
            string circle = f.PickRandom(_sampleCircles);
            string artist = f.PickRandom(_sampleArtists);
            string title = f.PickRandom(_mangaTitles);
            string series = f.Random.Bool(0.6f) ? $" ({f.PickRandom(_seriesNames)})" : "";

            // Generate 0-3 random tags
            string tags = string.Empty;
            int tagCount = f.Random.Int(0, 3);
            for (int i = 0; i < tagCount; i++)
            {
                tags += $" [{f.PickRandom(_commonTags)}]";
            }

            // Sometimes add curly brace tags
            if (f.Random.Bool(0.3f))
            {
                tags += $" {{{f.PickRandom(_commonTags)}}}";
            }

            // Sometimes add parenthesis tags
            if (f.Random.Bool(0.3f) && !series.Contains('('))
            {
                tags += $" ({f.PickRandom(_commonTags)})";
            }

            string filename = SanitizeFilename($"{event_}[{circle} ({artist})] {title}{series}{tags}");
            string extension = f.PickRandom(_items);

            return $"{filename}{extension}";
        }

        /// <summary>
        /// Sanitizes a filename by replacing invalid characters with a safe alternative.
        /// Used for generating filesystem-safe paths from metadata titles.
        /// </summary>
        public static string SanitizeFilename(string filename)
        {
            if (string.IsNullOrEmpty(filename)) return filename;

            // Common forbidden characters across filesystems (especially Windows)
            var forbiddenChars = new HashSet<char>(Path.GetInvalidFileNameChars())
            { ':', '/', '\\', '*', '?', '"', '<', '>', '|' };

            var sanitized = new string([.. filename.Select(c => forbiddenChars.Contains(c) ? '-' : c)]);

            // Remove any duplicate dashes created by replacement
            while (sanitized.Contains("--"))
            {
                sanitized = sanitized.Replace("--", "-");
            }

            return sanitized.Trim('-', ' ');
        }

        /// <summary>
        /// Generates a complete manga entity with all properties populated
        /// </summary>
        public Manga GenerateCompleteManga()
        {
            var manga = _mangaFaker.Generate();

            // Generate related entities
            var author = GenerateAuthor();
            var artist = GenerateArtist();
            var tag = GenerateTag();
            var series = GenerateSeries();
            var event_ = GenerateEvent();
            var group = GenerateGroup();
            var magazine = GenerateMagazine();

            // Initialize relationships
            manga.MangaAuthors = [new MangaAuthor { Author = author, Manga = manga }];
            manga.MangaArtists = [new MangaArtist { Artist = artist, Manga = manga }];
            manga.MangaTags = [new MangaTag { Tag = tag, Manga = manga }];
            manga.MangaSeries = [new MangaSeries { Series = series, Manga = manga }];
            manga.MangaEvents = [new MangaEvent { Event = event_, Manga = manga }];
            manga.MangaGroups = [new MangaGroup { Group = group, Manga = manga }];
            manga.MangaMagazines = [new MangaMagazine { Magazine = magazine, Manga = manga }];
            manga.MangaPages = [];

            return manga;
        }

        /// <summary>
        /// Generates a complete manga entity with specific properties overridden
        /// </summary>
        public Manga GenerateCompleteManga(int? mangaId = null, string? title = null, string? fileHash = null)
        {
            var manga = GenerateCompleteManga();

            if (mangaId.HasValue)
                manga.MangaId = mangaId.Value;

            if (!string.IsNullOrEmpty(title))
                manga.Title = title;
            else
                manga.Title = string.Empty;

            if (!string.IsNullOrEmpty(fileHash))
            {
                // Since FileHash is init-only, we need to create a new manga with the desired hash
                var newManga = new Manga
                {
                    MangaId = manga.MangaId,
                    Title = manga.Title,
                    Description = manga.Description,
                    Publisher = manga.Publisher,
                    Parodies = manga.Parodies,
                    PublicationDate = manga.PublicationDate,
                    ThumbnailPath = manga.ThumbnailPath,
                    FilePath = manga.FilePath,
                    FileHash = fileHash,
                    FileSize = manga.FileSize,
                    DateAdded = manga.DateAdded,
                    DateUpdated = manga.DateUpdated,
                    DateRead = manga.DateRead,
                    DateCompleted = manga.DateCompleted,
                    Rating = manga.Rating,
                    Status = manga.Status,
                    Source = manga.Source,
                    SourceId = manga.SourceId,
                    SourceUrl = manga.SourceUrl,
                    URL = manga.URL,
                    TotalPages = manga.TotalPages,
                    ExternalUrl = manga.ExternalUrl,
                    Language = manga.Language,
                    Characters = manga.Characters,
                    ThumbnailLastModified = manga.ThumbnailLastModified,
                    Locations = manga.Locations,
                    CreatedAt = manga.CreatedAt,
                    LastModified = manga.LastModified,
                    PublishedOn = manga.PublishedOn,
                    ViewCount = manga.ViewCount,
                    SearchCount = manga.SearchCount,
                    LastViewed = manga.LastViewed,
                    LastSearched = manga.LastSearched,
                    CategoryId = manga.CategoryId,
                    Category = manga.Category,
                    MangaTags = manga.MangaTags,
                    MangaAuthors = manga.MangaAuthors,
                    MangaArtists = manga.MangaArtists,
                    MangaSeries = manga.MangaSeries,
                    MangaEvents = manga.MangaEvents,
                    MangaGroups = manga.MangaGroups,
                    MangaMagazines = manga.MangaMagazines,
                    MangaPages = manga.MangaPages
                };

                return newManga;
            }

            return manga;
        }

        /// <summary>
        /// Generates multiple manga entities
        /// </summary>
        public List<Manga> GenerateMangas(int count)
        {
            return _mangaFaker.Generate(count);
        }

        /// <summary>
        /// Generates a manga with only required fields populated
        /// </summary>
        public Manga GenerateMinimalManga()
        {
            return new Manga
            {
                Title = _faker.Commerce.ProductName(),
                FilePath = _faker.System.FilePath(),
                CreatedAt = DateTime.UtcNow,
                LastModified = DateTime.UtcNow
            };
        }

        /// <summary>
        /// Generates a manga with a very long title (for edge case testing)
        /// </summary>
        public Manga GenerateLongTitleManga()
        {
            var manga = GenerateCompleteManga();
            manga.Title = _faker.Random.String2(1000);
            return manga;
        }

        /// <summary>
        /// Generates a manga with special characters in the title (for edge case testing)
        /// </summary>
        public Manga GenerateSpecialCharactersManga()
        {
            var manga = GenerateCompleteManga();
            manga.Title = "!@#$%^&*()_+<>?:\"{}|~`";
            return manga;
        }

        /// <summary>
        /// Generates a manga with empty string properties (for edge case testing)
        /// </summary>
        public Manga GenerateEmptyPropertiesManga()
        {
            var manga = GenerateCompleteManga();
            manga.Description = "";
            manga.Publisher = "";
            return manga;
        }

        /// <summary>
        /// Generates a complete author entity
        /// </summary>
        public Author GenerateAuthor()
        {
            var author = _authorFaker.Generate();
            // Create a new author with a unique name
            return new Author
            {
                Name = $"{author.Name}_{Guid.NewGuid().ToString().Substring(0, 8)}",
                Description = author.Description
            };
        }

        /// <summary>
        /// Generates multiple author entities
        /// </summary>
        public List<Author> GenerateAuthors(int count)
        {
            return [.. Enumerable.Range(0, count).Select(_ => GenerateAuthor())];
        }

        /// <summary>
        /// Generates a complete artist entity
        /// </summary>
        public Artist GenerateArtist()
        {
            var artist = _artistFaker.Generate();
            // Create a new artist with a unique name
            return new Artist
            {
                Name = $"{artist.Name}_{Guid.NewGuid().ToString()[..8]}",
                Description = artist.Description
            };
        }

        /// <summary>
        /// Generates multiple artist entities
        /// </summary>
        public List<Artist> GenerateArtists(int count)
        {
            return [.. Enumerable.Range(0, count).Select(_ => GenerateArtist())];
        }

        /// <summary>
        /// Generates a complete tag entity
        /// </summary>
        public Tag GenerateTag()
        {
            var tag = _tagFaker.Generate();
            // Create a new tag with a unique name
            return new Tag
            {
                TagName = $"{tag.TagName}_{Guid.NewGuid().ToString()[..8]}",
                Description = tag.Description,
                Prefix = tag.Prefix
            };
        }

        /// <summary>
        /// Generates multiple tag entities
        /// </summary>
        public List<Tag> GenerateTags(int count)
        {
            return [.. Enumerable.Range(0, count).Select(_ => GenerateTag())];
        }

        /// <summary>
        /// Generates a series entity
        /// </summary>
        public Series GenerateSeries()
        {
            var series = _seriesFaker.Generate();
            // Create a new series with a unique name
            return new Series
            {
                Name = $"{series.Name}_{Guid.NewGuid().ToString()[..8]}"
            };
        }

        /// <summary>
        /// Generates multiple series entities
        /// </summary>
        public List<Series> GenerateSeries(int count)
        {
            return [.. Enumerable.Range(0, count).Select(_ => GenerateSeries())];
        }

        /// <summary>
        /// Generates an event entity
        /// </summary>
        public Event GenerateEvent()
        {
            var event_ = _eventFaker.Generate();
            // Create a new event with a unique name
            return new Event
            {
                Name = $"{event_.Name}_{Guid.NewGuid().ToString()[..8]}",
                Description = event_.Description
            };
        }

        /// <summary>
        /// Generates a group entity
        /// </summary>
        public MangaReaderAPI.Data.Models.Group GenerateGroup()
        {
            var group = _groupFaker.Generate();
            // Create a new group with a unique name
            return new MangaReaderAPI.Data.Models.Group
            {
                Name = $"{group.Name}_{Guid.NewGuid().ToString()[..8]}"
            };
        }

        /// <summary>
        /// Generates a magazine entity
        /// </summary>
        public Magazine GenerateMagazine()
        {
            var magazine = _magazineFaker.Generate();
            // Create a new magazine with a unique name
            return new Magazine
            {
                Name = $"{magazine.Name}_{Guid.NewGuid().ToString()[..8]}",
                Description = magazine.Description
            };
        }

        /// <summary>
        /// Generates manga pages for a manga
        /// </summary>
        public List<MangaPage> GenerateMangaPages(int mangaId, int count)
        {
            var pages = new List<MangaPage>();

            for (int i = 0; i < count; i++)
            {
                pages.Add(new MangaPage
                {
                    MangaId = mangaId,
                    PageNumber = i + 1,
                    PageImagePath = $"/images/{Guid.NewGuid()}.jpg",
                    ThumbnailImagePath = $"/thumbnails/{Guid.NewGuid()}.jpg"
                });
            }

            return pages;
        }

        /// <summary>
        /// Creates a manga with related entities (authors, artists, tags, etc.)
        /// </summary>
        public Manga GenerateMangaWithRelations()
        {
            var manga = GenerateCompleteManga();

            // Generate related entities with more varied data
            var authors = GenerateAuthors(_faker.Random.Int(1, 3)); // 1-3 authors
            var artists = GenerateArtists(_faker.Random.Int(1, 2)); // 1-2 artists
            var tags = GenerateTags(_faker.Random.Int(3, 10)); // 3-10 tags
            var series = GenerateSeries();
            var events = new List<Event> { GenerateEvent() };
            var groups = new List<MangaReaderAPI.Data.Models.Group> { GenerateGroup() };
            var magazines = new List<Magazine> { GenerateMagazine() };

            // Create relationships with proper navigation properties
            manga.MangaAuthors = [.. authors.Select(a => new MangaAuthor { Author = a, Manga = manga })];
            manga.MangaArtists = [.. artists.Select(a => new MangaArtist { Artist = a, Manga = manga })];
            manga.MangaTags = [.. tags.Select(t => new MangaTag { Tag = t, Manga = manga })];
            manga.MangaSeries = [new MangaSeries { Series = series, Manga = manga }];
            manga.MangaEvents = [.. events.Select(e => new MangaEvent { Event = e, Manga = manga })];
            manga.MangaGroups = [.. groups.Select(g => new MangaGroup { Group = g, Manga = manga })];
            manga.MangaMagazines = [.. magazines.Select(m => new MangaMagazine { Magazine = m, Manga = manga })];

            return manga;
        }

        /// <summary>
        /// Generates a manga with foreign languages, special characters, emojis, and symbols
        /// </summary>
        public Manga GenerateMultiLanguageManga()
        {
            var manga = GenerateCompleteManga();

            // Japanese title with emoji and special characters
            manga.Title = "ワンピース 🏴‍☠️ ONE PIECE *★☆♥♦♣♠";

            // Korean description
            manga.Description = "원피스는 일본의 만화가 오다 에이치로가 그린 만화이다. 해적왕을 꿈꾸는 소년 루피의 모험을 그린 작품으로, 1997년부터 연재되고 있다.";

            // Chinese publisher
            manga.Publisher = "集英社 (Shueisha)";

            // Mix of languages and special characters for characters
            manga.Characters = [
                "モンキー・D・ルフィ", // Japanese
                "로로노아 조로", // Korean
                "娜美", // Chinese
                "Usopp 🏹", // English with emoji
                "Sanji 🍳", // English with emoji
                "Tony Tony Chopper 🦌", // English with emoji
                "Nico Robin 📚", // English with emoji
                "Franky ⚙️", // English with emoji
                "Brook 🎻", // English with emoji
                "Jinbe 🐋" // English with emoji
            ];

            // Locations with special characters and different languages
            manga.Locations =
            [
                "East Blue 🌊",
                "Grand Line 🧭",
                "新世界 (New World)",
                "ワノ国 (Wano)",
                "アラバスタ王国 (Alabasta)",
                "드레스로자 (Dressrosa)",
                "魚人島 (Fishman Island)"
            ];

            // Status with special characters
            manga.Status = "連載中 (Ongoing) ⏳";

            // Source with asterisks
            manga.Source = "**Weekly Shōnen Jump**";

            return manga;
        }

        /// <summary>
        /// Generates a manga with extremely long text containing special characters
        /// </summary>
        public Manga GenerateExtremeTextManga()
        {
            var manga = GenerateCompleteManga();

            // Very long title with repeated special characters
            manga.Title = "Test " + new string('★', 100) + new string('☆', 100) + " Manga";

            // Description with lots of emojis
            var emojis = "😀😃😄😁😆😅😂🤣😊😇🙂🙃😉😌😍🥰😘😗😙😚😋😛😝😜🤪🤨🧐🤓😎🤩🥳😏😒😞😔😟😕🙁☹️😣😖😫😩🥺😢😭😤😠😡🤬🤯😳🥵🥶😱😨😰😥😓🤗🤔🤭🤫🤥😶😐😑😬🙄😯😦😧😮😲🥱😴🤤😪😵🤐🥴🤢🤮🤧😷🤒🤕🤑🤠";
            manga.Description = "Description with many emojis: " + new string(emojis.ToCharArray());

            // Publisher with HTML-like content
            manga.Publisher = "<script>alert('XSS Test')</script> Publisher & Co. Ltd.";

            return manga;
        }

        /// <summary>
        /// Generates multiple manga with relationships
        /// </summary>
        public List<Manga> GenerateManga(int count)
        {
            var mangas = new List<Manga>();
            for (int i = 0; i < count; i++)
            {
                mangas.Add(GenerateCompleteManga());
            }
            return mangas;
        }

        /// <summary>
        /// Generates a manga with a standard sample filename pattern
        /// </summary>
        public Manga GenerateStandardSampleManga()
        {
            string circle = _faker.PickRandom(_sampleCircles);
            string artist = _faker.PickRandom(_sampleArtists);
            string title = _faker.PickRandom(_mangaTitles);
            string series = _faker.PickRandom(_seriesNames);
            string event_ = _faker.PickRandom(_sampleEvents);

            string filename = $"({event_}) [{circle} ({artist})] {title} ({series}) [Tag1] [Tag2]";
            string filePath = $"/path/to/{filename}.cbz";

            return new Manga
            {
                Title = title,
                FilePath = filePath,
                FileHash = $"sample_hash_{Guid.NewGuid()}",
                CreatedAt = DateTime.UtcNow,
                LastModified = DateTime.UtcNow
            };
        }

        /// <summary>
        /// Generates a manga with a Japanese title and metadata
        /// </summary>
        public static Manga GenerateJapaneseManga()
        {
            string filename = "(C102) [サークル名 (作家名)] 日本語タイトル (シリーズ名) [タグ1] [タグ2]";
            string filePath = $"/path/to/japanese/{filename}.cbz";

            return new Manga
            {
                Title = "日本語タイトル",
                FilePath = filePath,
                FileHash = $"japanese_hash_{Guid.NewGuid()}",
                CreatedAt = DateTime.UtcNow,
                LastModified = DateTime.UtcNow
            };
        }

        /// <summary>
        /// Generates a manga with complex filename pattern including nested brackets
        /// </summary>
        public static Manga GenerateComplexPatternManga()
        {
            string filename = "(C105) [Group [Subgroup] (Artist)] Nested Brackets Manga (Series) [Tag1]";
            string filePath = $"/path/to/complex/{filename}.cbz";

            return new Manga
            {
                Title = "Nested Brackets Manga",
                FilePath = filePath,
                FileHash = $"complex_hash_{Guid.NewGuid()}",
                CreatedAt = DateTime.UtcNow,
                LastModified = DateTime.UtcNow
            };
        }

        /// <summary>
        /// Generates a manga with special characters in the filename
        /// </summary>
        public static Manga GenerateSpecialCharactersFilenameManga()
        {
            string filename = "[Studio★☆ (Artist-Name!)] Special Characters & Symbols Manga [Tag#1] {Tag@2}";
            string filePath = $"/path/to/special/{filename}.cbz";

            return new Manga
            {
                Title = "Special Characters & Symbols Manga",
                FilePath = filePath,
                FileHash = $"special_hash_{Guid.NewGuid()}",
                CreatedAt = DateTime.UtcNow,
                LastModified = DateTime.UtcNow
            };
        }

        /// <summary>
        /// Generates a manga with multiple artists in the filename
        /// </summary>
        public static Manga GenerateMultipleArtistsManga()
        {
            string filename = "[Circle Name (Artist1, Artist2, Artist3)] Multiple Artists Manga [Tag1]";
            string filePath = $"/path/to/multiple-artists/{filename}.cbz";

            return new Manga
            {
                Title = "Multiple Artists Manga",
                FilePath = filePath,
                FileHash = $"multiple_artists_hash_{Guid.NewGuid()}",
                CreatedAt = DateTime.UtcNow,
                LastModified = DateTime.UtcNow
            };
        }

        /// <summary>
        /// Generates a set of manga with various sample patterns
        /// </summary>
        public List<Manga> GenerateVariousPatternMangas(int count = 5)
        {
            var patterns = new List<Func<Manga>>
            {
                GenerateStandardSampleManga,
                GenerateJapaneseManga,
                GenerateComplexPatternManga,
                GenerateSpecialCharactersFilenameManga,
                GenerateMultipleArtistsManga,
                () => {
                    var manga = GenerateCompleteManga();
                    manga.FilePath = GenerateRealisticFilePath(_faker);
                    return manga;
                }
            };

            var result = new List<Manga>();
            for (int i = 0; i < count; i++)
            {
                var patternFunc = _faker.PickRandom(patterns);
                result.Add(patternFunc());
            }

            return result;
        }

        /// <summary>
        /// Generates a pair of manga with the same hash but different metadata
        /// </summary>
        public static (Manga Original, Manga Duplicate) GenerateDuplicateHashMangas()
        {
            string hash = $"duplicate_hash_{Guid.NewGuid()}";

            string filename1 = "(C103) [Circle A (Artist A)] Manga Title (Series A) [Tag1] [Tag2]";
            string filePath1 = $"/path/to/original/{filename1}.cbz";

            string filename2 = "(C104) [Circle B (Artist B)] Alternative Title (Series B) [Tag3] [Tag4]";
            string filePath2 = $"/path/to/duplicate/{filename2}.cbz";

            var manga1 = new Manga
            {
                Title = "Manga Title (Series A)",
                FilePath = filePath1,
                FileHash = hash,
                CreatedAt = DateTime.UtcNow,
                LastModified = DateTime.UtcNow
            };

            var manga2 = new Manga
            {
                Title = "Alternative Title (Series B)",
                FilePath = filePath2,
                FileHash = hash,
                CreatedAt = DateTime.UtcNow,
                LastModified = DateTime.UtcNow
            };

            return (manga1, manga2);
        }

        /// <summary>
        /// Seeds the database with a custom number of test data items with comprehensive properties
        /// </summary>
        /// <param name="dbContext">The database context to seed</param>
        /// <param name="mangaCount">Number of manga to create</param>
        /// <param name="tagCount">Number of tags to create</param>
        /// <param name="authorCount">Number of authors to create</param>
        /// <param name="seriesCount">Number of series to create</param>
        /// <param name="artistCount">Number of artists to create</param>
        /// <param name="groupCount">Number of groups to create</param>
        /// <param name="eventCount">Number of events to create</param>
        /// <param name="magazineCount">Number of magazines to create</param>
        public void SeedCustomTestData(
            AppDbContext dbContext,
            int mangaCount = 3,
            int tagCount = 5,
            int authorCount = 3,
            int seriesCount = 2,
            int artistCount = 2,
            int groupCount = 2,
            int eventCount = 2,
            int magazineCount = 2)
        {
            // Create tags
            var tags = GenerateTags(tagCount);
            dbContext.Tags.AddRange(tags);

            // Create authors
            var authors = GenerateAuthors(authorCount);
            dbContext.Authors.AddRange(authors);

            // Create artists
            var artists = GenerateArtists(artistCount);
            dbContext.Artists.AddRange(artists);

            // Create series
            var series = GenerateSeries(seriesCount);
            dbContext.Series.AddRange(series);

            // Create groups
            var groups = new List<MangaReaderAPI.Data.Models.Group>();
            for (int i = 0; i < groupCount; i++)
            {
                groups.Add(GenerateGroup());
            }
            dbContext.Groups.AddRange(groups);

            // Create events
            var events = new List<Event>();
            for (int i = 0; i < eventCount; i++)
            {
                events.Add(GenerateEvent());
            }
            dbContext.Events.AddRange(events);

            // Create magazines
            var magazines = new List<Magazine>();
            for (int i = 0; i < magazineCount; i++)
            {
                magazines.Add(GenerateMagazine());
            }
            dbContext.Magazines.AddRange(magazines);

            // Save related entities to get their IDs
            dbContext.SaveChanges();

            // Add test manga data
            var testMangas = new List<Manga>();
            var random = new Random();

            for (int i = 0; i < mangaCount; i++)
            {
                var manga = new Manga
                {
                    Title = $"Test Manga {i + 1}",
                    Description = $"Description for Test Manga {i + 1} with detailed information about the plot and characters.",
                    Publisher = $"Publisher {i % 3 + 1}",
                    Parodies = new List<string> { $"Parody {i % 5 + 1}", $"Parody {(i + 2) % 5 + 1}" },
                    PublicationDate = DateTime.UtcNow.AddMonths(-random.Next(1, 36)),
                    ThumbnailPath = $"/thumbnails/manga{i + 1}.jpg",
                    FilePath = $"/manga/Test Manga {i + 1}.cbz",
                    FileHash = $"hash-manga-{i + 1}",
                    FileSize = 10485760 + (i * 5242880), // 10MB + i*5MB
                    DateAdded = DateTime.UtcNow.AddDays(-random.Next(1, 180)),
                    DateUpdated = DateTime.UtcNow.AddDays(-random.Next(1, 30)),
                    DateRead = random.Next(0, 10) > 2 ? DateTime.UtcNow.AddDays(-random.Next(1, 20)) : null,
                    DateCompleted = random.Next(0, 10) > 5 ? DateTime.UtcNow.AddDays(-random.Next(1, 15)) : null,
                    Rating = random.Next(1, 11),
                    Status = random.Next(0, 10) > 7 ? "Ongoing" : "Completed",
                    Source = random.Next(0, 10) > 5 ? "MangaDex" : "Official Website",
                    SourceId = $"manga-{i + 1}-source-id",
                    SourceUrl = $"https://example.com/manga/{i + 1}",
                    URL = $"https://example.com/manga/{i + 1}",
                    TotalPages = 100 + random.Next(1, 200),
                    ExternalUrl = $"https://example.com/manga/{i + 1}",
                    Language = random.Next(0, 10) > 7 ? "Japanese" : "English",
                    Characters = new List<string> {
                        $"Character {i * 3 + 1}",
                        $"Character {i * 3 + 2}",
                        $"Character {i * 3 + 3}"
                    },
                    ThumbnailLastModified = DateTime.UtcNow.AddDays(-random.Next(1, 30)),
                    Locations = new List<string> {
                        $"Location {i * 2 + 1}",
                        $"Location {i * 2 + 2}"
                    },
                    CreatedAt = DateTime.UtcNow.AddDays(-random.Next(30, 180)),
                    LastModified = DateTime.UtcNow.AddDays(-random.Next(1, 30)),
                    PublishedOn = DateTime.UtcNow.AddMonths(-random.Next(1, 36)),
                    ViewCount = random.Next(0, 500),
                    SearchCount = random.Next(0, 200),
                    LastViewed = DateTime.UtcNow.AddDays(-random.Next(1, 14)),
                    LastSearched = DateTime.UtcNow.AddDays(-random.Next(1, 14)),
                    MangaTags = new List<MangaTag>(),
                    MangaAuthors = new List<MangaAuthor>(),
                    MangaArtists = new List<MangaArtist>(),
                    MangaSeries = new List<MangaSeries>(),
                    MangaEvents = new List<MangaEvent>(),
                    MangaGroups = new List<MangaGroup>(),
                    MangaMagazines = new List<MangaMagazine>(),
                    MangaPages = new List<MangaPage>()
                };

                testMangas.Add(manga);
            }

            // Add relationships to mangas - distribute relationships evenly
            for (int i = 0; i < mangaCount; i++)
            {
                // Add 1-3 tags to each manga
                int tagStart = i % tagCount;
                int tagEnd = Math.Min(tagStart + 3, tagCount);
                for (int t = tagStart; t < tagEnd; t++)
                {
                    testMangas[i].MangaTags.Add(new MangaTag
                    {
                        MangaId = i + 1,
                        TagId = tags[t % tagCount].TagId,
                        Tag = tags[t % tagCount]
                    });
                }

                // Add 1-2 authors to each manga
                int authorStart = i % authorCount;
                int authorEnd = Math.Min(authorStart + 2, authorCount);
                for (int a = authorStart; a < authorEnd; a++)
                {
                    testMangas[i].MangaAuthors.Add(new MangaAuthor
                    {
                        MangaId = i + 1,
                        AuthorId = authors[a % authorCount].AuthorId,
                        Author = authors[a % authorCount]
                    });
                }

                // Add 1-2 artists to each manga
                int artistStart = i % artistCount;
                int artistEnd = Math.Min(artistStart + 2, artistCount);
                for (int a = artistStart; a < artistEnd; a++)
                {
                    testMangas[i].MangaArtists.Add(new MangaArtist
                    {
                        MangaId = i + 1,
                        ArtistId = artists[a % artistCount].ArtistId,
                        Artist = artists[a % artistCount]
                    });
                }

                // Add 1 series to each manga
                testMangas[i].MangaSeries.Add(new MangaSeries
                {
                    MangaId = i + 1,
                    SeriesId = series[i % seriesCount].SeriesId,
                    Series = series[i % seriesCount]
                });

                // Add 1 event to each manga
                testMangas[i].MangaEvents.Add(new MangaEvent
                {
                    MangaId = i + 1,
                    EventId = events[i % eventCount].EventId,
                    Event = events[i % eventCount]
                });

                // Add groups to manga
                foreach (var group in groups.Take(random.Next(1, 3)))
                {
                    testMangas[i].MangaGroups.Add(new MangaGroup
                    {
                        MangaId = i + 1,
                        GroupId = group.Id,
                        Group = group
                    });
                }

                // Add 1 magazine to each manga
                testMangas[i].MangaMagazines.Add(new MangaMagazine
                {
                    MangaId = i + 1,
                    MagazineId = magazines[i % magazineCount].MagazineId,
                    Magazine = magazines[i % magazineCount]
                });

                // Add 5 pages to each manga
                for (int p = 1; p <= 5; p++)
                {
                    testMangas[i].MangaPages.Add(new MangaPage
                    {
                        MangaId = i + 1,
                        PageNumber = p,
                        PageImagePath = $"/images/manga{i + 1}/page{p}.jpg",
                        ThumbnailImagePath = $"/thumbnails/manga{i + 1}/page{p}.jpg"
                    });
                }
            }

            dbContext.Mangas.AddRange(testMangas);
            dbContext.SaveChanges();
        }

        /// <summary>
        /// Seeds the database with a large amount of test data for performance testing
        /// </summary>
        /// <param name="dbContext">The database context to seed</param>
        /// <param name="mangaCount">Number of manga to create</param>
        public void SeedPerformanceTestData(AppDbContext dbContext, int mangaCount = 100)
        {
            // For performance testing, we want a larger dataset
            // Create a reasonable number of related entities
            int tagCount = 20;
            int authorCount = 15;
            int seriesCount = 10;
            int groupCount = 8;
            int eventCount = 5;

            // Create tags
            var tags = GenerateTags(tagCount);
            dbContext.Tags.AddRange(tags);

            // Create authors
            var authors = GenerateAuthors(authorCount);
            dbContext.Authors.AddRange(authors);

            // Create series
            var series = GenerateSeries(seriesCount);
            dbContext.Series.AddRange(series);

            // Create groups
            var groups = new List<MangaReaderAPI.Data.Models.Group>();
            for (int i = 0; i < groupCount; i++)
            {
                groups.Add(GenerateGroup());
            }
            dbContext.Groups.AddRange(groups);

            // Create events
            var events = new List<Event>();
            for (int i = 0; i < eventCount; i++)
            {
                events.Add(GenerateEvent());
            }
            dbContext.Events.AddRange(events);

            // Save related entities first to get their IDs
            dbContext.SaveChanges();

            // Generate manga in batches to avoid memory issues
            const int batchSize = 25;
            var random = new Random();

            for (int batch = 0; batch < mangaCount / batchSize + 1; batch++)
            {
                int currentBatchSize = Math.Min(batchSize, mangaCount - batch * batchSize);
                if (currentBatchSize <= 0) break;

                var mangas = new List<Manga>();

                for (int i = 0; i < currentBatchSize; i++)
                {
                    int mangaId = batch * batchSize + i + 1;
                    var manga = GenerateCompleteManga(mangaId, $"Performance Test Manga {mangaId}", fileHash: $"perf-hash-{mangaId}");

                    // Add 1-5 random tags
                    int tagQuantity = random.Next(1, 6);
                    for (int t = 0; t < tagQuantity; t++)
                    {
                        int tagIndex = random.Next(0, tagCount);
                        manga.MangaTags.Add(new MangaTag
                        {
                            MangaId = mangaId,
                            TagId = tags[tagIndex].TagId,
                            Tag = tags[tagIndex]
                        });
                    }

                    // Add 1-3 random authors
                    int authorQuantity = random.Next(1, 4);
                    for (int a = 0; a < authorQuantity; a++)
                    {
                        int authorIndex = random.Next(0, authorCount);
                        manga.MangaAuthors.Add(new MangaAuthor
                        {
                            MangaId = mangaId,
                            AuthorId = authors[authorIndex].AuthorId,
                            Author = authors[authorIndex]
                        });
                    }

                    // Add 0-2 random series
                    int seriesQuantity = random.Next(0, 3);
                    for (int s = 0; s < seriesQuantity; s++)
                    {
                        int seriesIndex = random.Next(0, seriesCount);
                        manga.MangaSeries.Add(new MangaSeries
                        {
                            MangaId = mangaId,
                            SeriesId = series[seriesIndex].SeriesId,
                            Series = series[seriesIndex]
                        });
                    }

                    // Add 0-1 random groups
                    if (random.Next(0, 2) > 0)
                    {
                        int groupIndex = random.Next(0, groupCount);
                        manga.MangaGroups.Add(new MangaGroup
                        {
                            MangaId = mangaId,
                            GroupId = groups[groupIndex].Id,
                            Group = groups[groupIndex]
                        });
                    }

                    // Add 0-1 random events
                    if (random.Next(0, 2) > 0)
                    {
                        int eventIndex = random.Next(0, eventCount);
                        manga.MangaEvents.Add(new MangaEvent
                        {
                            MangaId = mangaId,
                            EventId = events[eventIndex].EventId,
                            Event = events[eventIndex]
                        });
                    }

                    mangas.Add(manga);
                }

                // Add and save this batch
                dbContext.Mangas.AddRange(mangas);
                dbContext.SaveChanges();
            }
        }

        /// <summary>
        /// Seeds the database with a basic set of test data with more comprehensive manga properties
        /// </summary>
        /// <param name="dbContext">The database context to seed</param>
        public void SeedBasicTestData(AppDbContext dbContext)
        {
            // Create tags
            var tags = GenerateTags(5);
            dbContext.Tags.AddRange(tags);

            // Create authors
            var authors = GenerateAuthors(3);
            dbContext.Authors.AddRange(authors);

            // Create artists
            var artists = GenerateArtists(2);
            dbContext.Artists.AddRange(artists);

            // Create series
            var series = GenerateSeries(2);
            dbContext.Series.AddRange(series);

            // Create groups
            var groups = new List<MangaReaderAPI.Data.Models.Group>
            {
                GenerateGroup(),
                GenerateGroup()
            };
            dbContext.Groups.AddRange(groups);

            // Create events
            var events = new List<Event>
            {
                GenerateEvent(),
                GenerateEvent()
            };
            dbContext.Events.AddRange(events);

            // Create magazines
            var magazines = new List<Magazine>
            {
                GenerateMagazine(),
                GenerateMagazine()
            };
            dbContext.Magazines.AddRange(magazines);

            // Save related entities to get their IDs
            dbContext.SaveChanges();

            // Add test manga data with comprehensive properties
            var testMangas = new List<Manga>
            {
                new Manga
                {
                    Title = "Awesome Manga Collection",
                    Description = "A collection of the most popular manga series with amazing artwork and compelling storylines.",
                    Publisher = "Manga Publishers Inc.",
                    Parodies = new List<string> { "Popular Anime 1", "Famous Game 2" },
                    PublicationDate = DateTime.UtcNow.AddYears(-2),
                    ThumbnailPath = "/thumbnails/manga1.jpg",
                    FilePath = "/manga/Awesome Manga Collection.cbz",
                    FileHash = "hash-manga-1",
                    FileSize = 15728640, // 15 MB
                    DateAdded = DateTime.UtcNow.AddMonths(-6),
                    DateUpdated = DateTime.UtcNow.AddDays(-30),
                    DateRead = DateTime.UtcNow.AddDays(-15),
                    DateCompleted = DateTime.UtcNow.AddDays(-14),
                    Rating = 8,
                    Status = "Completed",
                    Source = "MangaDex",
                    SourceId = "manga-1-source-id",
                    SourceUrl = "https://mangadex.org/title/manga-1",
                    URL = "https://example.com/manga/1",
                    TotalPages = 180,
                    ExternalUrl = "https://example.com/manga/1",
                    Language = "English",
                    Characters = new List<string> { "Main Character", "Love Interest", "Villain", "Best Friend" },
                    ThumbnailLastModified = DateTime.UtcNow.AddDays(-30),
                    Locations = new List<string> { "School", "City", "Beach", "Mountains" },
                    CreatedAt = DateTime.UtcNow.AddMonths(-6),
                    LastModified = DateTime.UtcNow.AddDays(-2),
                    PublishedOn = DateTime.UtcNow.AddYears(-2),
                    ViewCount = 120,
                    SearchCount = 45,
                    LastViewed = DateTime.UtcNow.AddDays(-2),
                    LastSearched = DateTime.UtcNow.AddDays(-5)
                },
                new Manga
                {
                    Title = "Manga Collection Vol.2",
                    Description = "The second volume of our amazing manga collection featuring more great stories.",
                    Publisher = "Manga Publishers Inc.",
                    Parodies = new List<string> { "Popular Anime 2", "Famous Game 3" },
                    PublicationDate = DateTime.UtcNow.AddYears(-1),
                    ThumbnailPath = "/thumbnails/manga2.jpg",
                    FilePath = "/manga/Manga Collection Vol.2.cbz",
                    FileHash = "hash-manga-2",
                    FileSize = 20971520, // 20 MB
                    DateAdded = DateTime.UtcNow.AddMonths(-4),
                    DateUpdated = DateTime.UtcNow.AddDays(-20),
                    DateRead = DateTime.UtcNow.AddDays(-10),
                    DateCompleted = DateTime.UtcNow.AddDays(-9),
                    Rating = 9,
                    Status = "Completed",
                    Source = "MangaDex",
                    SourceId = "manga-2-source-id",
                    SourceUrl = "https://mangadex.org/title/manga-2",
                    URL = "https://example.com/manga/2",
                    TotalPages = 200,
                    ExternalUrl = "https://example.com/manga/2",
                    Language = "English",
                    Characters = new List<string> { "Main Character 2", "Love Interest 2", "Villain 2", "Best Friend 2" },
                    ThumbnailLastModified = DateTime.UtcNow.AddDays(-20),
                    Locations = new List<string> { "School 2", "City 2", "Beach 2", "Mountains 2" },
                    CreatedAt = DateTime.UtcNow.AddMonths(-4),
                    LastModified = DateTime.UtcNow.AddDays(-1),
                    PublishedOn = DateTime.UtcNow.AddYears(-1),
                    ViewCount = 150,
                    SearchCount = 60,
                    LastViewed = DateTime.UtcNow.AddDays(-1),
                    LastSearched = DateTime.UtcNow.AddDays(-3)
                },
                new Manga
                {
                    Title = "Special Edition Manga",
                    Description = "A special edition manga with unique artwork and an exclusive storyline.",
                    Publisher = "Premium Manga Publishers",
                    Parodies = new List<string> { "Popular Game 2", "Famous Movie 4" },
                    PublicationDate = DateTime.UtcNow.AddMonths(-8),
                    ThumbnailPath = "/thumbnails/manga3.jpg",
                    FilePath = "/manga/Special Edition Manga.cbz",
                    FileHash = "hash-manga-3",
                    FileSize = 31457280, // 30 MB
                    DateAdded = DateTime.UtcNow.AddMonths(-2),
                    DateUpdated = DateTime.UtcNow.AddDays(-10),
                    DateRead = DateTime.UtcNow.AddDays(-5),
                    DateCompleted = null, // Not completed yet
                    Rating = 10,
                    Status = "Ongoing",
                    Source = "Official Website",
                    SourceId = "manga-3-source-id",
                    SourceUrl = "https://specialmanga.com/title/special-edition",
                    URL = "https://example.com/manga/3",
                    TotalPages = 156,
                    ExternalUrl = "https://example.com/manga/3",
                    Language = "Japanese",
                    Characters = new List<string> { "Protagonist", "Antagonist", "Supporting Character 1", "Supporting Character 2" },
                    ThumbnailLastModified = DateTime.UtcNow.AddDays(-10),
                    Locations = new List<string> { "Modern City", "Secret Lab", "Ancient Ruins" },
                    CreatedAt = DateTime.UtcNow.AddMonths(-2),
                    LastModified = DateTime.UtcNow.AddHours(-12),
                    PublishedOn = DateTime.UtcNow.AddMonths(-8),
                    ViewCount = 210,
                    SearchCount = 75,
                    LastViewed = DateTime.UtcNow.AddDays(-1),
                    LastSearched = DateTime.UtcNow.AddDays(-2)
                }
            };

            // Add the manga records first to get their IDs
            dbContext.Mangas.AddRange(testMangas);
            dbContext.SaveChanges();

            // Now add relationships using the generated IDs
            for (int i = 0; i < testMangas.Count; i++)
            {
                var manga = testMangas[i];

                // Initialize collections if they are null
                manga.MangaTags = manga.MangaTags ?? new List<MangaTag>();
                manga.MangaAuthors = manga.MangaAuthors ?? new List<MangaAuthor>();
                manga.MangaArtists = manga.MangaArtists ?? new List<MangaArtist>();
                manga.MangaSeries = manga.MangaSeries ?? new List<MangaSeries>();
                manga.MangaEvents = manga.MangaEvents ?? new List<MangaEvent>();
                manga.MangaGroups = manga.MangaGroups ?? new List<MangaGroup>();
                manga.MangaMagazines = manga.MangaMagazines ?? new List<MangaMagazine>();
                manga.MangaPages = manga.MangaPages ?? new List<MangaPage>();

                // Add 2-3 tags to each manga
                var tagCount = _faker.Random.Int(2, 3);
                var usedTagIndices = new HashSet<int>();
                for (int j = 0; j < tagCount; j++)
                {
                    int tagIndex;
                    do
                    {
                        tagIndex = _faker.Random.Int(0, tags.Count - 1);
                    } while (usedTagIndices.Contains(tagIndex));
                    usedTagIndices.Add(tagIndex);

                    var mangaTag = new MangaTag
                    {
                        MangaId = manga.MangaId,
                        TagId = tags[tagIndex].TagId,
                        Tag = tags[tagIndex],
                        Manga = manga
                    };

                    // Add to both database and in-memory object
                    dbContext.MangaTags.Add(mangaTag);
                    manga.MangaTags.Add(mangaTag);
                }

                // Add 1-2 authors to each manga
                var authorCount = _faker.Random.Int(1, 2);
                var usedAuthorIndices = new HashSet<int>();
                for (int j = 0; j < authorCount; j++)
                {
                    int authorIndex;
                    do
                    {
                        authorIndex = _faker.Random.Int(0, authors.Count - 1);
                    } while (usedAuthorIndices.Contains(authorIndex));
                    usedAuthorIndices.Add(authorIndex);

                    var mangaAuthor = new MangaAuthor
                    {
                        MangaId = manga.MangaId,
                        AuthorId = authors[authorIndex].AuthorId,
                        Author = authors[authorIndex],
                        Manga = manga
                    };

                    // Add to both database and in-memory object
                    dbContext.MangaAuthors.Add(mangaAuthor);
                    manga.MangaAuthors.Add(mangaAuthor);
                }

                // Add 1-2 artists to each manga
                var artistCount = _faker.Random.Int(1, 2);
                var usedArtistIndices = new HashSet<int>();
                for (int j = 0; j < artistCount; j++)
                {
                    int artistIndex;
                    do
                    {
                        artistIndex = _faker.Random.Int(0, artists.Count - 1);
                    } while (usedArtistIndices.Contains(artistIndex));
                    usedArtistIndices.Add(artistIndex);

                    var mangaArtist = new MangaArtist
                    {
                        MangaId = manga.MangaId,
                        ArtistId = artists[artistIndex].ArtistId,
                        Artist = artists[artistIndex],
                        Manga = manga
                    };

                    // Add to both database and in-memory object
                    dbContext.MangaArtists.Add(mangaArtist);
                    manga.MangaArtists.Add(mangaArtist);
                }

                // Add 1 series to each manga
                int seriesIndex = _faker.Random.Int(0, series.Count - 1);
                var mangaSeries = new MangaSeries
                {
                    MangaId = manga.MangaId,
                    SeriesId = series[seriesIndex].SeriesId,
                    Series = series[seriesIndex],
                    Manga = manga
                };
                dbContext.MangaSeries.Add(mangaSeries);
                manga.MangaSeries.Add(mangaSeries);

                // Add 1 event to each manga
                int eventIndex = _faker.Random.Int(0, events.Count - 1);
                var mangaEvent = new MangaEvent
                {
                    MangaId = manga.MangaId,
                    EventId = events[eventIndex].EventId,
                    Event = events[eventIndex],
                    Manga = manga
                };
                dbContext.MangaEvents.Add(mangaEvent);
                manga.MangaEvents.Add(mangaEvent);

                // Add 1-2 groups to each manga
                var groupCount = _faker.Random.Int(1, 2);
                var usedGroupIndices = new HashSet<int>();
                for (int j = 0; j < groupCount; j++)
                {
                    int groupIndex;
                    do
                    {
                        groupIndex = _faker.Random.Int(0, groups.Count - 1);
                    } while (usedGroupIndices.Contains(groupIndex));
                    usedGroupIndices.Add(groupIndex);

                    var mangaGroup = new MangaGroup
                    {
                        MangaId = manga.MangaId,
                        GroupId = groups[groupIndex].Id,
                        Group = groups[groupIndex],
                        Manga = manga
                    };

                    // Add to both database and in-memory object
                    dbContext.MangaGroups.Add(mangaGroup);
                    manga.MangaGroups.Add(mangaGroup);
                }

                // Add 1 magazine to each manga
                int magazineIndex = _faker.Random.Int(0, magazines.Count - 1);
                var mangaMagazine = new MangaMagazine
                {
                    MangaId = manga.MangaId,
                    MagazineId = magazines[magazineIndex].MagazineId,
                    Magazine = magazines[magazineIndex],
                    Manga = manga
                };
                dbContext.MangaMagazines.Add(mangaMagazine);
                manga.MangaMagazines.Add(mangaMagazine);

                // Add 5 pages to each manga
                for (int p = 1; p <= 5; p++)
                {
                    var mangaPage = new MangaPage
                    {
                        MangaId = manga.MangaId,
                        PageNumber = p,
                        PageImagePath = $"/images/manga{i + 1}/page{p}.jpg",
                        ThumbnailImagePath = $"/thumbnails/manga{i + 1}/page{p}.jpg",
                        Manga = manga
                    };
                    dbContext.MangaPages.Add(mangaPage);
                    manga.MangaPages.Add(mangaPage);
                }
            }

            // Save all relationships
            dbContext.SaveChanges();
        }

        /// <summary>
        /// Represents a test case for filename parsing with expected results
        /// </summary>
        public class FilenameParseTestCase
        {
            public string Filename { get; set; } = string.Empty;
            public string ExpectedTitle { get; set; } = string.Empty;
            public string ExpectedCircle { get; set; } = string.Empty;
            public string ExpectedSeries { get; set; } = string.Empty;
            public string ExpectedArtist { get; set; } = string.Empty;
            public string ExpectedEvent { get; set; } = string.Empty;
            public string[] ExpectedTags { get; set; } = Array.Empty<string>();
        }

        /// <summary>
        /// Generates a collection of test cases for filename parsing tests with expected results
        /// </summary>
        public IEnumerable<FilenameParseTestCase> GenerateFileParsingTestCases()
        {
            return new[]
            {
                new FilenameParseTestCase
                {
                    Filename = "(C99) [Circle (Artist)] Title (Series) [Tag]",
                    ExpectedTitle = "Title",
                    ExpectedCircle = "Circle",
                    ExpectedSeries = "Series",
                    ExpectedArtist = "Artist",
                    ExpectedEvent = "C99",
                    ExpectedTags = new[] { "Tag" }
                },
                new FilenameParseTestCase
                {
                    Filename = "[Circle (Artist)] Title (Series) [Tag]",
                    ExpectedTitle = "Title",
                    ExpectedCircle = "Circle",
                    ExpectedSeries = "Series",
                    ExpectedArtist = "Artist",
                    ExpectedEvent = "",
                    ExpectedTags = new[] { "Tag" }
                },
                new FilenameParseTestCase
                {
                    Filename = "(C99) [Circle (Artist)] Title [Tag]",
                    ExpectedTitle = "Title",
                    ExpectedCircle = "Circle",
                    ExpectedSeries = "",
                    ExpectedArtist = "Artist",
                    ExpectedEvent = "C99",
                    ExpectedTags = new[] { "Tag" }
                },
                new FilenameParseTestCase
                {
                    Filename = "(C99) [Circle (Artist)] Title (Series) [Tag1] [Tag2] {Tag3}",
                    ExpectedTitle = "Title",
                    ExpectedCircle = "Circle",
                    ExpectedSeries = "Series",
                    ExpectedArtist = "Artist",
                    ExpectedEvent = "C99",
                    ExpectedTags = new[] { "Tag1", "Tag2", "Tag3" }
                },
                new FilenameParseTestCase
                {
                    Filename = "(Comic★Market) [サークル☆名 (アーティスト-名!)] 特殊文字＆記号タイトル (シリーズ名) [タグ1] [タグ2]",
                    ExpectedTitle = "特殊文字＆記号タイトル",
                    ExpectedCircle = "サークル☆名",
                    ExpectedSeries = "シリーズ名",
                    ExpectedArtist = "アーティスト-名!",
                    ExpectedEvent = "Comic★Market",
                    ExpectedTags = new[] { "タグ1", "タグ2" }
                },
                new FilenameParseTestCase
                {
                    Filename = "[Circle (Artist1 & Artist2)] Title",
                    ExpectedTitle = "Title",
                    ExpectedCircle = "Circle",
                    ExpectedSeries = "",
                    ExpectedArtist = "Artist1 & Artist2",
                    ExpectedEvent = "",
                    ExpectedTags = []
                },
                new FilenameParseTestCase
                {
                    Filename = "Just a Title.zip",
                    ExpectedTitle = "Just a Title",
                    ExpectedCircle = "",
                    ExpectedSeries = "",
                    ExpectedArtist = "",
                    ExpectedEvent = "",
                    ExpectedTags = []
                },
                new FilenameParseTestCase
                {
                    Filename = "(C99) [Circle (Artist)] 1.0 (Series)",
                    ExpectedTitle = "1.0",
                    ExpectedCircle = "Circle",
                    ExpectedSeries = "Series",
                    ExpectedArtist = "Artist",
                    ExpectedEvent = "C99",
                    ExpectedTags = []
                },
                new FilenameParseTestCase
                {
                    Filename = "(C99)_[Circle_(Artist)]_Title_(Series)",
                    ExpectedTitle = "Title",
                    ExpectedCircle = "Circle",
                    ExpectedSeries = "Series",
                    ExpectedArtist = "Artist",
                    ExpectedEvent = "C99",
                    ExpectedTags = []
                },
                new FilenameParseTestCase
                {
                    Filename = "(C099) [サークル (Artist-Name)] Title With Spaces (Meta Series 123) [tag-1] [タグ２] {complex tag}",
                    ExpectedTitle = "Title With Spaces",
                    ExpectedCircle = "サークル",
                    ExpectedSeries = "Meta Series 123",
                    ExpectedArtist = "Artist-Name",
                    ExpectedEvent = "C099",
                    ExpectedTags = ["tag-1", "タグ２", "complex tag"]
                }
            };
        }

        /// <summary>
        /// Generates real-world scenario test cases for filename parsing
        /// </summary>
        public IEnumerable<FilenameParseTestCase> GenerateRealWorldScenarioTestCases()
        {
            return [
                new FilenameParseTestCase
                {
                    Filename = "(C101) [Famous Circle (Well Known Artist)] Amazing Title (Popular Series) [tag1] [tag2]",
                    ExpectedTitle = "Amazing Title",
                    ExpectedCircle = "Famous Circle",
                    ExpectedArtist = "Well Known Artist",
                    ExpectedSeries = "Popular Series",
                    ExpectedEvent = "C101",
                    ExpectedTags = ["tag1", "tag2"]
                },
                new FilenameParseTestCase
                {
                    Filename = "[Studio★☆ (Artist-Name!)] Special Characters & Symbols [digital]",
                    ExpectedTitle = "Special Characters & Symbols",
                    ExpectedCircle = "Studio★☆",
                    ExpectedArtist = "Artist-Name!",
                    ExpectedSeries = "",
                    ExpectedEvent = "",
                    ExpectedTags = ["digital"]
                },
                new FilenameParseTestCase
                {
                    Filename = "(コミケ97) [サークル名 (作家名)] 日本語タイトル (シリーズ名) [タグ1]",
                    ExpectedTitle = "日本語タイトル",
                    ExpectedCircle = "サークル名",
                    ExpectedArtist = "作家名",
                    ExpectedSeries = "シリーズ名",
                    ExpectedEvent = "コミケ97",
                    ExpectedTags = ["タグ1"]
                },
                new FilenameParseTestCase
                {
                    Filename = "(C100) [Circle Name (Artist1, Artist2)] Multiple Artists Example",
                    ExpectedTitle = "Multiple Artists Example",
                    ExpectedCircle = "Circle Name",
                    ExpectedArtist = "Artist1, Artist2",
                    ExpectedSeries = "",
                    ExpectedEvent = "C100",
                    ExpectedTags = []
                },
                new FilenameParseTestCase
                {
                    Filename = "[Group Name] Title Only",
                    ExpectedTitle = "[Group Name] Title Only",
                    ExpectedCircle = "",
                    ExpectedArtist = "",
                    ExpectedSeries = "",
                    ExpectedEvent = "",
                    ExpectedTags = []
                }
            ];
        }

        /// <summary>
        /// Generates a collection of test filenames with their file extensions for testing extension handling
        /// </summary>
        public IEnumerable<(string Filename, string ExpectedTitle)> GenerateFileExtensionTestCases()
        {
            return [
                ("[Circle (Artist)] Title.zip", "Title"),
                ("[Circle (Artist)] Title.cbz", "Title"),
                ("[Circle (Artist)] Title.rar", "Title"),
                ("[Circle (Artist)] Title.cbr", "Title")
            ];
        }

        /// <summary>
        /// Generates a collection of sample-style filenames with specific components
        /// </summary>
        public IEnumerable<FilenameParseTestCase> GenerateSampleStyleTestCases(int count = 5)
        {
            var testCases = new List<FilenameParseTestCase>();

            for (int i = 0; i < count; i++)
            {
                var eventName = $"C10{i}";
                var circleName = $"Test Circle {i}";
                var artistName = $"Test Artist {i}";
                var title = $"Test Sample Title {i}";
                var seriesName = $"Test Series {i}";
                var tags = new[] { $"tag{i}1", $"tag{i}2" };

                var filename = $"({eventName}) [{circleName} ({artistName})] {title} ({seriesName}) [{tags[0]}] [{tags[1]}]";

                testCases.Add(new FilenameParseTestCase
                {
                    Filename = filename,
                    ExpectedTitle = title,
                    ExpectedCircle = circleName,
                    ExpectedSeries = seriesName,
                    ExpectedArtist = artistName,
                    ExpectedEvent = eventName,
                    ExpectedTags = tags
                });
            }

            return testCases;
        }

        /// <summary>
        /// Generates a large batch of varied filenames for stress testing parsers
        /// </summary>
        public IEnumerable<string> GenerateVariedFilenamesBatch(int count = 100)
        {
            var testCases = new List<string>();

            // Generate events
            var events = _sampleEvents.ToArray();

            // Generate circles
            var circles = _sampleCircles.ToArray();

            // Generate artists
            var artists = _sampleArtists.ToArray();

            // Generate titles
            var titles = _mangaTitles.Take(20).ToArray();

            // Generate series
            var series = _seriesNames.ToArray();

            // Generate tags
            var tags = _commonTags.ToArray();

            // Generate combinations
            for (int i = 0; i < count; i++)
            {
                // Vary the format randomly
                var rnd = new Random(i); // Use consistent seed for reproducibility
                var evt = events[rnd.Next(events.Length)];
                var circle = circles[rnd.Next(circles.Length)];
                var artist = artists[rnd.Next(artists.Length)];
                var title = titles[rnd.Next(titles.Length)];

                // Sometimes include series, sometimes don't
                string seriesPart = rnd.Next(2) == 0
                    ? $" ({series[rnd.Next(series.Length)]})"
                    : "";

                // Vary the number of tags
                string tagsPart = "";
                int tagCount = rnd.Next(4); // 0 to 3 tags
                for (int j = 0; j < tagCount; j++)
                {
                    tagsPart += $" [{tags[rnd.Next(tags.Length)]}]";
                }

                // Sometimes add curly brace tags
                if (rnd.Next(3) == 0) // 1/3 chance
                {
                    tagsPart += $" {{{tags[rnd.Next(tags.Length)]}}}";
                }

                // Sometimes include the event, sometimes don't
                string eventPart = rnd.Next(5) < 4 // 4/5 chance to include event
                    ? $"({evt}) "
                    : "";

                // Build the filename
                string filename = $"{eventPart}[{circle} ({artist})] {title}{seriesPart}{tagsPart}";
                testCases.Add(filename);
            }

            return testCases;
        }

        /// <summary>
        /// Generates a list of sample-style filenames for testing
        /// </summary>
        /// <param name="count">Number of filenames to generate</param>
        /// <returns>List of generated filenames</returns>
        public List<string> GenerateSampleFilenames(int count)
        {
            var filenames = new List<string>();

            for (int i = 0; i < count; i++)
            {
                int eventNum = _faker.Random.Int(1, 10);
                int circleNum = _faker.Random.Int(1, 10);
                int artistNum = _faker.Random.Int(1, 10);
                int titleNum = _faker.Random.Int(1, 10);
                int seriesNum = _faker.Random.Int(1, 10);

                string filename = $"(Test Event {eventNum}) [Test Circle {circleNum} (Test Artist {artistNum})] Test Sample Title {titleNum} (Test Series {seriesNum})";
                filenames.Add(filename);
            }

            return filenames;
        }

        /// <summary>
        /// Generates a metadata dictionary from a manga object, simulating what a metadata reader might return
        /// </summary>
        public static Dictionary<string, object> GenerateMetadataDictionary(Manga manga)
        {
            var metadata = new Dictionary<string, object>
            {
                { "title", manga.Title },
                { "description", manga.Description ?? "" },
                { "publisher", manga.Publisher ?? "" },
                { "source", manga.Source ?? "" },
                { "sourceUrl", manga.SourceUrl ?? "" },
                { "totalPages", manga.TotalPages },
                { "language", manga.Language ?? "" },
                { "status", manga.Status ?? "" },
                { "rating", manga.Rating }
            };

            if (manga.MangaAuthors != null && manga.MangaAuthors.Count != 0)
            {
                metadata["authors"] = manga.MangaAuthors.Select(a => a.Author!.Name).ToList();
                metadata["author"] = string.Join(", ", manga.MangaAuthors.Select(a => a.Author!.Name));
            }

            if (manga.MangaArtists != null && manga.MangaArtists.Count != 0)
            {
                metadata["artists"] = manga.MangaArtists.Select(a => a.Artist!.Name).ToList();
                metadata["artist"] = string.Join(", ", manga.MangaArtists.Select(a => a.Artist!.Name));
            }

            if (manga.MangaTags != null && manga.MangaTags.Count != 0)
            {
                metadata["tags"] = manga.MangaTags.Select(t => t.Tag.TagName).ToList();
            }

            if (manga.MangaSeries != null && manga.MangaSeries.Count != 0)
            {
                metadata["series"] = manga.MangaSeries.First().Series!.Name;
            }

            if (manga.MangaPages != null && manga.MangaPages.Count != 0)
            {
                metadata["pages"] = manga.MangaPages.Count;
            }

            return metadata;
        }
    }

    // Consider implementing the Builder pattern for test data
    // Example improvement:
    public class MangaBuilder
    {
        private readonly Manga _manga = new();

        public MangaBuilder WithTitle(string title)
        {
            _manga.Title = title;
            return this;
        }

        public MangaBuilder WithAuthor(Author author)
        {
            _manga.MangaAuthors ??= [];

            _manga.MangaAuthors.Add(new MangaAuthor { AuthorId = author.AuthorId, Manga = _manga });
            return this;
        }

        // Add more builder methods

        public Manga Build()
        {
            return _manga;
        }
    }
}