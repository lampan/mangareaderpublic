using System.Text.Json;
using System.Text.Json.Serialization;
using MangaReaderAPI.Data.Models;

namespace MangaReaderAPI.Utils
{
    public class MangaConverter : JsonConverter<Manga>
    {
        public override Manga Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.StartObject)
                throw new JsonException();

            var manga = new Manga();
            while (reader.Read())
            {
                if (reader.TokenType == JsonTokenType.EndObject)
                    return manga;

                if (reader.TokenType != JsonTokenType.PropertyName)
                    throw new JsonException();

                string? propertyName = reader.GetString();
                reader.Read();

                try
                {
                    switch (propertyName)
                    {
                        case "MangaId":
                            manga.MangaId = reader.GetInt32();
                            break;
                        case "Title":
                            manga.Title = reader.GetString();
                            break;
                        case "MangaAuthors":
                            manga.MangaAuthors = DeserializeComplexList<MangaAuthor>(ref reader, options);
                            break;
                        case "MangaArtists":
                            manga.MangaArtists = DeserializeComplexList<MangaArtist>(ref reader, options);
                            break;
                        case "Parodies":
                            manga.Parodies = JsonSerializer.Deserialize<List<string>>(ref reader, options);
                            break;
                        case "Characters":
                            manga.Characters = JsonSerializer.Deserialize<List<string>>(ref reader, options);
                            break;
                        case "MangaGroups":
                            manga.MangaGroups = DeserializeComplexList<MangaGroup>(ref reader, options);
                            break;
                        case "MangaEvents":
                            manga.MangaEvents = DeserializeComplexList<MangaEvent>(ref reader, options);
                            break;
                        case "MangaSeries":
                            manga.MangaSeries = DeserializeComplexList<MangaSeries>(ref reader, options);
                            break;
                        case "MangaMagazines":
                            manga.MangaMagazines = DeserializeComplexList<MangaMagazine>(ref reader, options);
                            break;
                        case "Language":
                            manga.Language = reader.GetString();
                            break;
                        case "Description":
                            manga.Description = reader.GetString();
                            break;
                        case "ThumbnailPath":
                            manga.ThumbnailPath = reader.GetString();
                            break;
                        case "Publisher":
                            manga.Publisher = reader.GetString();
                            break;
                        case "PublicationDate":
                            if (reader.TokenType == JsonTokenType.String && DateTimeOffset.TryParse(reader.GetString(), out var publicationDate))
                                manga.PublicationDate = publicationDate;
                            break;
                        case "DateAdded":
                            if (reader.TokenType == JsonTokenType.String && DateTimeOffset.TryParse(reader.GetString(), out var dateAdded))
                                manga.DateAdded = dateAdded;
                            break;
                        case "DateUpdated":
                            if (reader.TokenType == JsonTokenType.String && DateTimeOffset.TryParse(reader.GetString(), out var dateUpdated))
                                manga.DateUpdated = dateUpdated;
                            break;
                        case "DateRead":
                            if (reader.TokenType == JsonTokenType.String && DateTimeOffset.TryParse(reader.GetString(), out var dateRead))
                                manga.DateRead = dateRead;
                            break;
                        case "DateCompleted":
                            if (reader.TokenType == JsonTokenType.String && DateTimeOffset.TryParse(reader.GetString(), out var dateCompleted))
                                manga.DateCompleted = dateCompleted;
                            break;
                        case "LastViewed":
                            if (reader.TokenType == JsonTokenType.String && DateTimeOffset.TryParse(reader.GetString(), out var lastViewed))
                                manga.LastViewed = lastViewed;
                            break;
                        case "LastSearched":
                            if (reader.TokenType == JsonTokenType.String && DateTimeOffset.TryParse(reader.GetString(), out var lastSearched))
                                manga.LastSearched = lastSearched;
                            break;
                        case "ViewCount":
                            if (reader.TokenType == JsonTokenType.Number)
                                manga.ViewCount = reader.GetInt32();
                            break;
                        case "SearchCount":
                            if (reader.TokenType == JsonTokenType.Number)
                                manga.SearchCount = reader.GetInt32();
                            break;
                        case "Rating":
                            if (reader.TokenType == JsonTokenType.Number)
                                manga.Rating = reader.GetInt32();
                            break;
                        case "Status":
                            manga.Status = reader.GetString();
                            break;
                        case "Source":
                            manga.Source = reader.GetString();
                            break;
                        case "FilePath":
                            manga.FilePath = reader.GetString();
                            break;
                        case "SourceId":
                            manga.SourceId = reader.GetString();
                            break;
                        case "SourceUrl":
                            manga.SourceUrl = reader.GetString();
                            break;
                        case "TotalPages":
                            if (reader.TokenType == JsonTokenType.Number)
                                manga.TotalPages = reader.GetInt32();
                            break;
                        case "FileSize":
                            if (reader.TokenType == JsonTokenType.Number)
                                manga.FileSize = reader.GetInt64();
                            break;
                        case "MangaTags":
                            manga.MangaTags = new List<MangaTag>();
                            if (reader.TokenType == JsonTokenType.StartArray)
                            {
                                while (reader.Read())
                                {
                                    if (reader.TokenType == JsonTokenType.EndArray)
                                        break;

                                    if (reader.TokenType == JsonTokenType.StartObject)
                                    {
                                        var mangaTag = new MangaTag();
                                        while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
                                        {
                                            if (reader.TokenType == JsonTokenType.PropertyName)
                                            {
                                                string? tagPropertyName = reader.GetString();
                                                reader.Read();
                                                switch (tagPropertyName)
                                                {
                                                    case "MangaTagId":
                                                        mangaTag.MangaTagId = reader.GetInt32();
                                                        break;
                                                    case "MangaId":
                                                        mangaTag.MangaId = reader.GetInt32();
                                                        break;
                                                    case "TagId":
                                                        mangaTag.TagId = reader.GetInt32();
                                                        break;
                                                    case "TagName":
                                                        mangaTag.Tag = new Tag { TagName = reader.GetString() };
                                                        break;
                                                    case "Prefix":
                                                        if (mangaTag.Tag != null)
                                                            mangaTag.Tag.Prefix = reader.GetString();
                                                        break;
                                                }
                                            }
                                        }
                                        manga.MangaTags.Add(mangaTag);
                                    }
                                }
                            }
                            break;
                        default:
                            reader.Skip();
                            break;
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"MangaConverter: Failed to deserialize property: {ex.Message}");
                    reader.Skip();
                }
            }

            throw new JsonException();
        }

        public override void Write(Utf8JsonWriter writer, Manga value, JsonSerializerOptions options)
        {
            writer.WriteStartObject();

            writer.WriteNumber("MangaId", value.MangaId);
            writer.WriteString("Title", value.Title);
            WriteComplexList(writer, "MangaAuthors", value.MangaAuthors, options);
            WriteComplexList(writer, "MangaArtists", value.MangaArtists, options);
            writer.WritePropertyName("Parodies");
            JsonSerializer.Serialize(writer, value.Parodies, options);
            writer.WritePropertyName("Characters");
            JsonSerializer.Serialize(writer, value.Characters, options);
            WriteComplexList(writer, "MangaGroups", value.MangaGroups, options);
            WriteComplexList(writer, "MangaEvents", value.MangaEvents, options);
            WriteComplexList(writer, "MangaSeries", value.MangaSeries, options);
            WriteComplexList(writer, "MangaMagazines", value.MangaMagazines, options);
            writer.WriteString("Language", value.Language);
            writer.WriteString("Description", value.Description);
            writer.WriteString("ThumbnailPath", value.ThumbnailPath);
            writer.WriteString("Publisher", value.Publisher);
            writer.WriteString("PublicationDate", value.PublicationDate?.ToString("O"));
            writer.WriteString("DateAdded", value.DateAdded?.ToString("O"));
            writer.WriteString("DateUpdated", value.DateUpdated?.ToString("O"));
            writer.WriteString("DateRead", value.DateRead?.ToString("O"));
            writer.WriteString("DateCompleted", value.DateCompleted?.ToString("O"));
            writer.WriteString("LastViewed", value.LastViewed.ToString("O"));
            writer.WriteString("LastSearched", value.LastSearched.ToString("O"));
            writer.WriteNumber("ViewCount", value.ViewCount);
            writer.WriteNumber("SearchCount", value.SearchCount);
            writer.WriteNumber("Rating", value.Rating ?? 0);
            writer.WriteString("Status", value.Status);
            writer.WriteString("Source", value.Source);
            writer.WriteString("SourceId", value.SourceId);
            writer.WriteString("SourceUrl", value.SourceUrl);
            writer.WriteNumber("TotalPages", value.TotalPages ?? 0);
            writer.WriteNumber("FileSize", value.FileSize);
            writer.WriteString("FilePath", value.FilePath);
            foreach (var mangaTag in value.MangaTags)
            {
                writer.WriteStartObject();
                writer.WriteNumber("MangaTagId", mangaTag.MangaTagId);
                writer.WriteNumber("MangaId", mangaTag.MangaId);
                writer.WriteNumber("TagId", mangaTag.TagId);
                writer.WriteString("TagName", mangaTag.Tag?.TagName);
                writer.WriteString("Prefix", mangaTag.Tag?.Prefix);
                writer.WriteEndObject();
            }

            writer.WriteEndObject();
        }

        private static List<T> DeserializeComplexList<T>(ref Utf8JsonReader reader, JsonSerializerOptions options) where T : class, new()
        {
            if (reader.TokenType != JsonTokenType.StartArray)
                throw new JsonException();

            var list = new List<T>();
            while (reader.Read())
            {
                if (reader.TokenType == JsonTokenType.EndArray)
                    return list;

                if (reader.TokenType == JsonTokenType.StartObject)
                {
                    var item = new T();
                    while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
                    {
                        if (reader.TokenType == JsonTokenType.PropertyName)
                        {
                            string? propertyName = reader.GetString();
                            reader.Read();
                            SetPropertyValue(item, propertyName, ref reader, options);
                        }
                    }
                    list.Add(item);
                }
            }

            throw new JsonException();
        }

        private static void SetPropertyValue<T>(T item, string? propertyName, ref Utf8JsonReader reader, JsonSerializerOptions options) where T : class
        {
            if (string.IsNullOrEmpty(propertyName))
                return;

            var property = typeof(T).GetProperty(propertyName);
            if (property != null)
            {
                try
                {
                    var value = JsonSerializer.Deserialize(ref reader, property.PropertyType, options);
                    property.SetValue(item, value);
                }
                catch
                {
                    // Log the exception if needed
                }
            }
        }

        private static void WriteComplexList<T>(Utf8JsonWriter writer, string propertyName, IEnumerable<T>? list, JsonSerializerOptions options) where T : class
        {
            if (list != null)
            {
                writer.WritePropertyName(propertyName);
                writer.WriteStartArray();
                foreach (var item in list)
                {
                    JsonSerializer.Serialize(writer, item, options);
                }
                writer.WriteEndArray();
            }
        }
    }
}