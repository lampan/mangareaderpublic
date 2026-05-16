using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using MangaReaderAPI.Data.Models.DTO;

namespace MangaReaderAPI.Utils
{
    public class MangaDtoConverter : JsonConverter<MangaDTO>
    {
        public override MangaDTO Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.StartObject)
                throw new JsonException();

            var mangaDto = new MangaDTO();
            while (reader.Read())
            {
                if (reader.TokenType == JsonTokenType.EndObject)
                    return mangaDto;

                if (reader.TokenType != JsonTokenType.PropertyName)
                    throw new JsonException();

                string? propertyName = reader.GetString();
                if (propertyName == null)
                    throw new JsonException("Property name cannot be null");

                reader.Read();

                try
                {
                    switch (propertyName)
                    {
                        case "MangaId":
                            mangaDto.MangaId = reader.GetInt32();
                            break;
                        case "Title":
                            mangaDto.Title = reader.GetString() ?? string.Empty;
                            break;
                        case "MangaAuthors":
                            mangaDto.MangaAuthors = DeserializeComplexList<MangaAuthorDTO>(ref reader, options);
                            break;
                        case "MangaArtists":
                            mangaDto.MangaArtists = DeserializeComplexList<MangaArtistDTO>(ref reader, options);
                            break;
                        case "Parodies":
                            mangaDto.Parodies = JsonSerializer.Deserialize<List<string>>(ref reader, options);
                            break;
                        case "Characters":
                            mangaDto.Characters = JsonSerializer.Deserialize<List<string>>(ref reader, options);
                            break;
                        case "MangaGroups":
                            mangaDto.MangaGroups = DeserializeComplexList<MangaGroupDTO>(ref reader, options);
                            break;
                        case "MangaEvents":
                            mangaDto.MangaEvents = DeserializeComplexList<MangaEventDTO>(ref reader, options);
                            break;
                        case "MangaSeries":
                            mangaDto.MangaSeries = DeserializeComplexList<MangaSeriesDTO>(ref reader, options);
                            break;
                        case "MangaMagazines":
                            mangaDto.MangaMagazines = DeserializeComplexList<MangaMagazineDTO>(ref reader, options);
                            break;
                        case "Language":
                            mangaDto.Language = reader.GetString();
                            break;
                        case "Description":
                            mangaDto.Description = reader.GetString();
                            break;
                        case "ThumbnailPath":
                            mangaDto.ThumbnailPath = reader.GetString();
                            break;
                        case "Publisher":
                            mangaDto.Publisher = reader.GetString();
                            break;
                        case "PublicationDate":
                            if (reader.TokenType == JsonTokenType.String && DateTimeOffset.TryParse(reader.GetString(), out var publicationDate))
                                mangaDto.PublicationDate = publicationDate;
                            break;
                        case "DateAdded":
                            if (reader.TokenType == JsonTokenType.String && DateTimeOffset.TryParse(reader.GetString(), out var dateAdded))
                                mangaDto.DateAdded = dateAdded;
                            break;
                        case "DateUpdated":
                            if (reader.TokenType == JsonTokenType.String && DateTimeOffset.TryParse(reader.GetString(), out var dateUpdated))
                                mangaDto.DateUpdated = dateUpdated;
                            break;
                        case "DateRead":
                            if (reader.TokenType == JsonTokenType.String && DateTimeOffset.TryParse(reader.GetString(), out var dateRead))
                                mangaDto.DateRead = dateRead;
                            break;
                        case "DateCompleted":
                            if (reader.TokenType == JsonTokenType.String && DateTimeOffset.TryParse(reader.GetString(), out var dateCompleted))
                                mangaDto.DateCompleted = dateCompleted;
                            break;
                        case "LastViewed":
                            if (reader.TokenType == JsonTokenType.String && DateTimeOffset.TryParse(reader.GetString(), out var lastViewed))
                                mangaDto.LastViewed = lastViewed;
                            break;
                        case "LastSearched":
                            if (reader.TokenType == JsonTokenType.String && DateTimeOffset.TryParse(reader.GetString(), out var lastSearched))
                                mangaDto.LastSearched = lastSearched;
                            break;
                        case "ViewCount":
                            if (reader.TokenType == JsonTokenType.Number)
                                mangaDto.ViewCount = reader.GetInt32();
                            break;
                        case "SearchCount":
                            if (reader.TokenType == JsonTokenType.Number)
                                mangaDto.SearchCount = reader.GetInt32();
                            break;
                        case "Rating":
                            if (reader.TokenType == JsonTokenType.Number)
                                mangaDto.Rating = reader.GetInt32();
                            break;
                        case "Status":
                            mangaDto.Status = reader.GetString();
                            break;
                        case "Source":
                            mangaDto.Source = reader.GetString();
                            break;
                        case "FilePath":
                            mangaDto.FilePath = reader.GetString();
                            break;
                        case "SourceId":
                            mangaDto.SourceId = reader.GetString();
                            break;
                        case "SourceUrl":
                            mangaDto.SourceUrl = reader.GetString();
                            break;
                        case "TotalPages":
                            if (reader.TokenType == JsonTokenType.Number)
                                mangaDto.TotalPages = reader.GetInt32();
                            break;
                        case "FileSize":
                            if (reader.TokenType == JsonTokenType.Number)
                                mangaDto.FileSize = reader.GetInt64();
                            break;
                        case "MangaTags":
                            mangaDto.MangaTags = DeserializeComplexList<MangaTagDto>(ref reader, options);
                            break;
                        default:
                            reader.Skip();
                            break;
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"MangaDtoConverter: Failed to deserialize property: {ex.Message}");
                    reader.Skip();
                }
            }

            throw new JsonException();
        }

        public override void Write(Utf8JsonWriter writer, MangaDTO value, JsonSerializerOptions options)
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
            WriteComplexList(writer, "MangaTags", value.MangaTags, options);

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
                            if (propertyName != null)
                            {
                                SetPropertyValue(item, propertyName, ref reader, options);
                            }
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