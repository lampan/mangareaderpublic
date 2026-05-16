using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using MangaReaderAPI.Data.Interfaces;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;
using MangaReaderAPI.Models;
using MangaReaderAPI.Services;
using MangaReaderAPI.Services.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using SharpCompress.Archives;
using Test.Helpers;
using Xunit;
using Xunit.Abstractions;

namespace Test.Services
{
    [Trait("Category", "Services")]
    public class MangaFileScannerTests : MangaFileScannerBaseTests
    {
        public MangaFileScannerTests(ITestOutputHelper output) : base(output)
        {
        }


    }
}