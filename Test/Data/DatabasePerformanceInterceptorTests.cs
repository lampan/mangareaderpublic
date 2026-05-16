using System.Data.Common;
using System.Data;
using MangaReaderAPI.Data.Interceptors;
using MangaReaderAPI.Services.Interfaces;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace Test.Data
{
    public class DatabasePerformanceInterceptorTests
    {
        private readonly Mock<IPerformanceMetricsService> _metricsServiceMock;
        private readonly Mock<ILogger<DatabasePerformanceInterceptor>> _loggerMock;
        private readonly DatabasePerformanceInterceptor _interceptor;

        public DatabasePerformanceInterceptorTests()
        {
            _metricsServiceMock = new Mock<IPerformanceMetricsService>();
            _loggerMock = new Mock<ILogger<DatabasePerformanceInterceptor>>();
            _interceptor = new DatabasePerformanceInterceptor(_metricsServiceMock.Object, _loggerMock.Object);
        }

        [Fact]
        public void ReaderExecuted_ShouldRecordMetrics()
        {
            // Arrange
            var commandMock = new Mock<DbCommand>();
            commandMock.Setup(c => c.CommandText).Returns("SELECT * FROM Mangas");

            var eventData = new CommandExecutedEventData(
                null!, // EventDefinition
                (d, e) => "Message",
                null, // connection
                commandMock.Object, // command
                null, // context
                DbCommandMethod.ExecuteReader, // commandMethod
                Guid.NewGuid(), // connectionId
                Guid.NewGuid(), // commandId
                null, // statement
                false, // logParameterValues
                false, // detailedMetrics
                DateTimeOffset.UtcNow, // startTime
                TimeSpan.FromMilliseconds(100), // duration
                CommandSource.Unknown // commandSource
            );

            var resultMock = new Mock<DbDataReader>();

            // Act
            _interceptor.ReaderExecuted(commandMock.Object, eventData, resultMock.Object);

            // Assert
            _metricsServiceMock.Verify(m => m.RecordMetric("Database_TotalExecutionTime", 100), Times.Once);
            _metricsServiceMock.Verify(m => m.RecordMetric("Database_SELECT", 100), Times.Once);
        }

        [Fact]
        public void NonQueryExecuted_ShouldRecordMetrics()
        {
            // Arrange
            var commandMock = new Mock<DbCommand>();
            commandMock.Setup(c => c.CommandText).Returns("INSERT INTO JobHistory (...) VALUES (...)");

            var eventData = new CommandExecutedEventData(
                null!, // EventDefinition
                (d, e) => "Message",
                null, // connection
                commandMock.Object, // command
                null, // context
                DbCommandMethod.ExecuteNonQuery, // commandMethod
                Guid.NewGuid(), // connectionId
                Guid.NewGuid(), // commandId
                null, // statement
                false, // logParameterValues
                false, // detailedMetrics
                DateTimeOffset.UtcNow, // startTime
                TimeSpan.FromMilliseconds(50), // duration
                CommandSource.Unknown // commandSource
            );

            // Act
            _interceptor.NonQueryExecuted(commandMock.Object, eventData, 1);

            // Assert
            _metricsServiceMock.Verify(m => m.RecordMetric("Database_TotalExecutionTime", 50), Times.Once);
            _metricsServiceMock.Verify(m => m.RecordMetric("Database_INSERT", 50), Times.Once);
        }
    }
}
