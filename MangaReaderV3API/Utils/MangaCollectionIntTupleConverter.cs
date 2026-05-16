namespace MangaReaderAPI.Utils;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using MangaReaderAPI.Data.Models.DTO;

public class MangaSearchDtoCollectionIntTupleConverter : JsonConverter<(ICollection<MangaSearchDto>, int)>
{
    public override (ICollection<MangaSearchDto>, int) Read(
        ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw new JsonException("Expected start of object");
        }

        List<MangaSearchDto> mangaList = new List<MangaSearchDto>();

        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject)
            {
                return (mangaList, mangaList.Count);  // Using count as TotalCount
            }

            if (reader.TokenType == JsonTokenType.PropertyName)
            {
                string? propertyName = reader.GetString();
                reader.Read();

                if (propertyName == "$values")
                {
                    if (reader.TokenType != JsonTokenType.StartArray)
                    {
                        throw new JsonException("Expected start of array");
                    }

                    while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
                    {
                        if (reader.TokenType == JsonTokenType.StartObject)
                        {
                            var manga = ReadMangaSearchDto(ref reader, options);
                            mangaList.Add(manga);
                        }
                    }
                }
                else
                {
                    reader.Skip();
                }
            }
        }

        throw new JsonException("Unexpected end of JSON");
    }

    private static MangaSearchDto ReadMangaSearchDto(ref Utf8JsonReader reader, JsonSerializerOptions options)
    {
        var manga = new MangaSearchDto();

        while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
        {
            if (reader.TokenType == JsonTokenType.PropertyName)
            {
                string? propertyName = reader.GetString();
                reader.Read();

                switch (propertyName)
                {
                    case "MangaId":
                        manga.MangaId = reader.GetInt32();
                        break;
                    case "Title":
                        manga.Title = reader.GetString();
                        break;
                    case "DateAdded":
                        manga.DateAdded = reader.GetDateTimeOffset();
                        break;
                    case "DateUpdated":
                        manga.DateUpdated = reader.GetDateTimeOffset();
                        break;
                    case "MangaTags":
                        manga.MangaTags = ReadMangaTags(ref reader, options);
                        break;
                    default:
                        reader.Skip();
                        break;
                }
            }
        }

        return manga;
    }

    private static List<MangaTagDto> ReadMangaTags(ref Utf8JsonReader reader, JsonSerializerOptions options)
    {
        var tags = new List<MangaTagDto>();

        while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
        {
            if (reader.TokenType == JsonTokenType.PropertyName && reader.GetString() == "$values")
            {
                reader.Read();  // Move to start of array
                while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
                {
                    if (reader.TokenType == JsonTokenType.StartObject)
                    {
                        tags.Add(ReadMangaTagDto(ref reader, options));
                    }
                }
            }
            else
            {
                reader.Skip();
            }
        }

        return tags;
    }

    private static MangaTagDto ReadMangaTagDto(ref Utf8JsonReader reader, JsonSerializerOptions options)
    {
        var tag = new MangaTagDto();

        while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
        {
            if (reader.TokenType == JsonTokenType.PropertyName)
            {
                string? propertyName = reader.GetString();
                reader.Read();

                switch (propertyName)
                {
                    case "MangaTagId":
                        tag.MangaTagId = reader.GetInt32();
                        break;
                    case "MangaId":
                        tag.MangaId = reader.GetInt32();
                        break;
                    case "TagId":
                        tag.TagId = reader.GetInt32();
                        break;
                    case "TagName":
                        tag.TagName = reader.GetString();
                        break;
                    default:
                        reader.Skip();
                        break;
                }
            }
        }

        return tag;
    }

    public override void Write(
        Utf8JsonWriter writer, (ICollection<MangaSearchDto>, int) value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();

        writer.WritePropertyName("$values");
        writer.WriteStartArray();
        foreach (var mangaSearchDto in value.Item1)
        {
            JsonSerializer.Serialize(writer, mangaSearchDto, options);
        }
        writer.WriteEndArray();

        writer.WriteEndObject();
    }
}