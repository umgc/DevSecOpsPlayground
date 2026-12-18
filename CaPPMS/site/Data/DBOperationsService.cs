using System.Diagnostics.CodeAnalysis;
using CaPPMS.Attributes;
using CaPPMS.Extensions;
using CaPPMS.Model;
using Humanizer;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Octokit;
using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace CaPPMS.Data
{
    public class DBOperationsService
    {
        private const string ConnectionStringFormat = @"Data Source={0}";
        private const string RetriveStudentScoreDetailsFileName = "ReadStudentScoreDetails.sql";
        private const string ReadStudentScoresFileName = "ReadStudentScores.sql";
        private const string StudentDataBaseCreation = "StudentDataBaseCreation.sql";
        private const string TableNameNotFoundMessage = "Table name not found for type {0}. Skipping verification.";
        private static string readStudentScoreDetails;
        private static string readStudentScore;

        private static volatile int dbBroker;
        private static readonly TimeSpan brokerTimeout = TimeSpan.FromSeconds(10);

        static DBOperationsService()
        {
            readStudentScoreDetails = GetResourceData(RetriveStudentScoreDetailsFileName);
            readStudentScore = GetResourceData(ReadStudentScoresFileName);
        }

        private string connectionString;
        private string databaseFilePath;
        private ILogger? logger;

        public DBOperationsService(string dboperationsFilePath, ILogger? logger)
        {
            if (string.IsNullOrWhiteSpace(dboperationsFilePath))
            {
                dboperationsFilePath = Path.Combine("data", "StudentReviews.db");
            }

            // Normalize separators to forward slashes so Windows-style input
            // (e.g. "data\StudentReviews.db" from appsettings.json) resolves to a real
            // subfolder on Linux, where backslash is a literal filename char rather than
            // a separator. Path.Combine accepts forward slashes on every platform.
            string normalized = dboperationsFilePath.Replace('\\', '/');
            string fullFilePath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, normalized));

            // Make sure full path is in expected location
            if (!fullFilePath.StartsWith(AppContext.BaseDirectory, StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException("The database file path is not in the expected location.");
            }

            this.connectionString = string.Format(ConnectionStringFormat, fullFilePath);
            this.databaseFilePath = fullFilePath;
            this.logger = logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<DBOperationsService>.Instance;
        }

        /// <summary>
        /// Get Students List.
        /// </summary>
        /// <param name="classId">Class ID.</param>
        /// <returns>List of Students.</returns>
        public async Task<IEnumerable<Student>> GetStudentsByClassAsync(long classId = -1)
        {
            var students = new List<Student>();
            string query = "SELECT * FROM Students";
            if (classId > -1)
            {
                query += " WHERE ClassId = @classId";
            }

            SqliteParameter classParam = new("@classId", classId);
            await ExecuteQueryAsync(
                query,
                (reader, map) =>
                {
                    students.Add(reader.ConvertRecord<Student>(map));
                },
                classParam);

            return students.AsReadOnly();
        }

        /// <summary>
        /// Get Students List.
        /// </summary>
        /// <param name="teamId">Team ID.</param>
        /// <returns>List of Students.</returns>
        public async Task<IEnumerable<Student>> GetStudentsByTeamAsync(int teamId = -1)
        {
            var students = new List<Student>();
            string query = "SELECT * FROM Students";
            if (teamId > -1)
            {
                query += " WHERE TeamId = @teamId";
            }

            SqliteParameter teamParam = new("@teamId", teamId);
            await ExecuteQueryAsync(
                query,
                (reader, map) =>
                {
                    students.Add(reader.ConvertRecord<Student>(map));
                },
                teamParam);

            return students.AsReadOnly();
        }

        /// <summary>
        /// Get Student scores.
        /// </summary>
        /// <returns>List of scores.</returns>
        public async Task <IEnumerable<StudentScores>> GetStudentScoresAsync()
        {
            List<StudentScores> studentScores = [];
            await ExecuteQueryAsync(
                readStudentScore,
                (record, map) => studentScores.Add(record.ConvertRecord<StudentScores>(map)));
            return studentScores.AsReadOnly();
        }

        /// <summary>
        /// Gets list of student scores by student id.
        /// </summary>
        /// <param name="studentId"></param>
        /// <returns></returns>
        public async Task<IEnumerable<StudentScores>> GetStudentScoresAsync(int studentId)
        {
            List<StudentScores> studentScores = [];
            SqliteParameter parameter = new("@studentId", studentId);
            await ExecuteQueryAsync(
                readStudentScore,
                (record, map) => studentScores.Add(record.ConvertRecord<StudentScores>(map)),
                parameter);
            return studentScores.AsReadOnly();
        }

        /// <summary>
        /// Get student score details.
        /// </summary>
        /// <returns>List of student scores.</returns>
        public async Task<IEnumerable<StudentScores>> GetStudentScoreDetails()
        {
            List<StudentScores> studentScores = new List<StudentScores>();
            await ExecuteQueryAsync(
                readStudentScoreDetails,
                (record, map) => studentScores.Add(record.ConvertRecord<StudentScores>(map)));
            return studentScores.AsReadOnly();
        }

        /// <summary>
        /// Get number of weeks for the course.
        /// </summary>
        /// <returns></returns>
        public List<Tuple<int, string>> GetWeeks()
        { 
            int weeks = this.GetNumberOfWeeks();

            List<Tuple<int, string>> result = [];
            for (int i = 1; i <= weeks; i++)
            {
                result.Add(
                    Tuple.Create(
                        i,
                        i.ToWords(WordForm.Normal)
                        .ApplyCase(LetterCasing.Sentence)));
            }

            return result;
        }

        /// <summary>
        /// Gets the number of weeks a cohort is active.
        /// </summary>
        /// <returns>Default is 12 weeks, else what is configured.</returns>
        public int GetNumberOfWeeks()
        {
            string numWeeks = Program.GetConfigurationSetting("CourseWeeks");
            if (string.IsNullOrEmpty(numWeeks))
            {
                numWeeks = "12";
            }

            return int.Parse(numWeeks);
        }

        #region Get
        /// <summary>
        /// Gets records of a type.
        /// </summary>
        /// <typeparam name="T">Type of record to get.</typeparam>
        /// <param name="id">Id of record, if not given, all records will be retrieved.</param>
        /// <returns><see cref="IEnumerable{T}"/>.</returns>
        /// <exception cref="InvalidOperationException"></exception>
        public async Task<IEnumerable<T>> GetRecords<T>(long id = -1, string conditionItem = "ClassId") where T : ISqlTableModel, new()
        {
            List<T> records = new();

            // Get the table name.
            string? tableName = typeof(T).GetCustomAttribute<SqlTableNameAttribute>()?.TableName;
            if (string.IsNullOrEmpty(tableName))
            {
                throw new InvalidOperationException("Table name not found.");
            }

            // Build the query
            SqliteParameter parameter = new("@id", id);
            string query = $"SELECT * FROM {tableName};";
            if (id > -1)
            {
                query += $" WHERE {conditionItem} = @id";
            }

            // Execute
            await ExecuteQueryAsync(
                query,
                (record, map) => records.Add(record.ConvertRecord<T>(map)),
                parameter);
            return records.AsReadOnly();
        }

        #endregion
        /// <summary>
        /// Add a record to the database.
        /// </summary>
        /// <typeparam name="T">Type of record to add.</typeparam>
        /// <param name="record"></param>
        /// <returns></returns>
        /// <exception cref="InvalidOperationException"></exception>
        public async Task<bool> AddRecord<T>([AllowNull] T record) where T : ISqlTableModel, new()
        {
            ArgumentNullException.ThrowIfNull(record);

            // Get the table name.
            string? tableName = record.GetType().GetCustomAttribute<SqlTableNameAttribute>()?.TableName;
            if (string.IsNullOrEmpty(tableName))
            {
                throw new InvalidOperationException("Table name not found.");
            }

            // Get the properties
            PropertyInfo[] properties = record.GetType().GetProperties();

            // Get the properties that are not the ID
            PropertyInfo[] nonIdProperties = properties
                .Where(prop =>
                {
                    return prop.GetCustomAttribute<SqlIdPropertyAttribute>() == null
                    && prop.GetCustomAttribute<IgnoreDataMemberAttribute>() == null;
                })
                .ToArray();

            // Build the query
            string query = $"INSERT INTO {tableName} (";
            string values = "VALUES (";
            List<SqliteParameter> parameters = new();
            foreach (PropertyInfo property in nonIdProperties)
            {
                query += $"{property.Name}, ";
                values += $"@{property.Name}, ";
                parameters.Add(new SqliteParameter($"@{property.Name}", property.GetValue(record)));
            }

            query = query.TrimEnd(',', ' ') + ") ";
            values = values.TrimEnd(',', ' ') + ");";
            query += values;
            // Execute
            int result = await ExecuteNonQueryAsync(query, [.. parameters]);
            return result > -1;
        }

        /// <summary>
        /// Update a record in the database.
        /// </summary>
        /// <typeparam name="T">Type of record.</typeparam>
        /// <param name="record">Record to update.</param>
        /// <returns><c>true</c> if record changed > 0</returns>
        /// <exception cref="InvalidOperationException"></exception>
        public async Task<bool> UpdateRecord<T>([AllowNull] T record) where T : ISqlTableModel, new()
        {
            ArgumentNullException.ThrowIfNull(record);

            // Get the table name.
            string? tableName = record.GetType().GetCustomAttribute<SqlTableNameAttribute>()?.TableName;
            if (string.IsNullOrEmpty(tableName))
            {
                throw new InvalidOperationException("Table name not found.");
            }

            // Get the properties
            PropertyInfo[] properties = record.GetType().GetProperties();

            // Get the properties that are not the ID
            PropertyInfo[] nonIdProperties = properties
                .Where(prop =>
                {
                    return prop.GetCustomAttribute<SqlIdPropertyAttribute>() == null
                    && prop.GetCustomAttribute<IgnoreDataMemberAttribute>() == null;
                })
                .ToArray();

            PropertyInfo? id = properties.FirstOrDefault(prop => prop.GetCustomAttribute<SqlIdPropertyAttribute>() != null);
            if (id == null)
            {
                throw new InvalidOperationException("ID property not found.");
            }

            // Build the query
            string query = $"UPDATE {tableName}\n";

            // SET
            query += "SET ";
            List<SqliteParameter> parameters = new();
            foreach (PropertyInfo property in nonIdProperties)
            {
                query += $"{property.Name} = @{property.Name}, ";
                parameters.Add(new SqliteParameter($"@{property.Name}", property.GetValue(record)));
            }

            // Trim the fat.
            query = query.TrimEnd(',', ' ');

            // WHERE
            query += $"\nWHERE {id.Name} = {id.GetValue(record)};";

            // Execute
            int result = await ExecuteNonQueryAsync(query, [.. parameters]);
            return result > -1;
        }

        /// <summary>
        /// Remove a record from the database.
        /// </summary>
        /// <typeparam name="T">Type of record.</typeparam>
        /// <param name="record">Record to take action on.</param>
        /// <returns><c>true</c> if record changed > 0</returns>
        /// <exception cref="InvalidOperationException"></exception>
        public async Task<bool> RemoveRecord<T>([AllowNull] T record)
        {
            ArgumentNullException.ThrowIfNull(record);

            // Get the table name.
            string? tableName = record.GetType().GetCustomAttribute<SqlTableNameAttribute>()?.TableName;

            if (string.IsNullOrEmpty(tableName))
            {
                throw new InvalidOperationException("Table name not found.");
            }

            // Look for the ID property
            PropertyInfo? idProperty = record.GetType().GetProperties().FirstOrDefault(prop => prop.GetCustomAttribute<SqlIdPropertyAttribute>() != null);
            if (idProperty == null)
            {
                throw new InvalidOperationException("ID property not found.");
            }

            object? propertyValue = idProperty?.GetValue(record);
            if (propertyValue == null)
            {
                throw new InvalidOperationException("ID property value not found.");
            }

            // Execute
            string query = $"DELETE FROM {tableName} WHERE {idProperty?.Name} = @{idProperty?.Name};";
            List<SqliteParameter> parameters = new()
            {
                new SqliteParameter($"@{idProperty?.Name}", propertyValue)
            };
            int result = await ExecuteNonQueryAsync(query, [.. parameters]);
            return result > -1;
        }

        /// <summary>
        /// Ensure the database exists.
        /// </summary>
        /// <returns></returns>
        /// <exception cref="InvalidOperationException"></exception>
        public async Task EnsureDbExistsAsync()
        {
            DateTime timout = DateTime.Now.Add(brokerTimeout);
            while (Interlocked.CompareExchange(ref dbBroker, 1, 0) == 1)
            {
                await Task.Delay(100);

                if (DateTime.Now > timout)
                {
                    dbBroker = 0;
                    throw new InvalidOperationException("Access to DB not granted while trying to create. Blocked by previous request.");
                }
            }

            FileInfo dbFileInfo = new (this.databaseFilePath);
            dbFileInfo.Directory?.Create();

            if (!dbFileInfo.Exists)
            {
                try
                {
                    await CreateDbAsync();
                }
                catch (Exception ex)
                {
                    logger!.LogError($"Error creating database. Error:{ex.GetBaseException()}");
                }
            }

            // Verify database.
            // Can be that the database is created but the backing tables have changed.
            await VerifiyDatabase();

            dbBroker = 0;
        }

        private static string GetResourceData(string name)
        {
            string data = string.Empty;
            Assembly executing = Assembly.GetExecutingAssembly();
            string[] fileNames = executing.GetManifestResourceNames();
            foreach (string fileName in fileNames)
            {
                if (!fileName.EndsWith(name, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (!(executing.GetManifestResourceStream(fileName) is Stream stream))
                {
                    continue;
                }

                using (StreamReader sr = new StreamReader(stream))
                {
                    data = sr.ReadToEnd();
                }

                break;
            }

            if (string.IsNullOrEmpty(data))
            {
                throw new InvalidDataException($"Expected to find the requested data but didn't or is empty. File:{name}");
            }

            return data;
        }

        private async Task ExecuteQueryAsync(string query, Action<IDataReader, Dictionary<string, int>> readerAction, params SqliteParameter[] sqliteParameters)
        {
            using (SqliteConnection connection = new(connectionString))
            {
                try
                {
                    connection.Open();

                    using (SqliteCommand command = new(query, connection))
                    {
                        foreach (SqliteParameter param in sqliteParameters)
                        {
                            command.Parameters.Add(param);
                        }

                        using (IDataReader reader = await command.ExecuteReaderAsync())
                        {
                            Dictionary<string, int> columnMap = reader.GetColumnMap();
                            while (reader.Read())
                            {
                                readerAction?.Invoke(reader, columnMap);
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Error accessing the database: {ex.Message}");
                }
                finally
                {
                    connection.Close();
                }
            }
        }

        private async Task<int> ExecuteNonQueryAsync(string query, params SqliteParameter[] parameters)
        {
            int result = -1;
            try
            {
                using (SqliteConnection connection = new(connectionString))
                {
                    connection.Open();

                    using (SqliteCommand command = new(query, connection))
                    {
                        foreach (SqliteParameter param in parameters)
                        {
                            command.Parameters.Add(param);
                        }

                        result = await command.ExecuteNonQueryAsync();
                    }

                    connection.Close();
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error accessing the database: {ex.Message}");
            }

            return result;
        }

        private async Task CreateDbAsync()
        {
            this.logger!.LogDebug($"Creating database at {this.databaseFilePath}");
            string dbCreationScript = GetResourceData(StudentDataBaseCreation);
            try
            {
                int result = await ExecuteNonQueryAsync(dbCreationScript);
                this.logger!.LogDebug($"Database creation result: {result > -1}");
            }
            catch (Exception ex)
            {
                this.logger!.LogError($"Error creating database. Error:{ex.GetBaseException()}");
            }
        }

        private async Task VerifiyDatabase()
        {
            Type[] dbTypes = [.. Assembly.GetExecutingAssembly()
                .GetTypes()
                .Where(type => type.GetCustomAttribute<SqlTableNameAttribute>() != null)];

            foreach (Type type in dbTypes)
            {
                string tableName = ReflectionHelper.GetTableName(type);
                if (string.IsNullOrEmpty(tableName))
                {
                    logger!.LogWarning(TableNameNotFoundMessage, type.Name);
                    continue;
                }

                bool result = await VerifyColumnsExistAsync(type, tableName);
                if (result)
                {
                    logger!.LogDebug($"Table '{tableName}' verification succeeded for type '{type.Name}'.");
                }
                else
                {
                    logger!.LogWarning($"Table '{tableName}' verification failed for type '{type.Name}'.");
                }
            }
        }

        private async Task<bool> VerifyColumnsExistAsync(Type type, string tableName)
        {
            var properties = ReflectionHelper.GetNonIgnoredProperties(type);
            var columnNames = await GetColumnNamesFromDatabaseAsync(tableName);

            foreach (var property in properties)
            {
                if (!columnNames.Contains(property.Name))
                {
                    logger!.LogWarning($"Column '{property.Name}' does not exist in table '{tableName}'. Attempting to add it.");
                    bool columnAdded = await TryAddColumnAsync(tableName, property);
                    if (!columnAdded)
                    {
                        logger!.LogError($"Failed to add column '{property.Name}' to table '{tableName}'.");
                        return false;
                    }
                }
            }

            return true;
        }

        private async Task<bool> TryAddColumnAsync(string tableName, PropertyInfo property)
        {
            string columnType = GetSqlType(property.PropertyType);
            string query = $"ALTER TABLE {tableName} ADD COLUMN {property.Name} {columnType};";

            try
            {
                await ExecuteNonQueryAsync(query);
                return true;
            }
            catch (Exception ex)
            {
                logger!.LogError($"Error adding column '{property.Name}' to table '{tableName}': {ex.Message}");
                return false;
            }
        }

        private string GetSqlType(Type type)
        {
            if (type == typeof(int) || type == typeof(long))
            {
                return "INTEGER";
            }
            if (type == typeof(string) || type == typeof(IEnumerable<string>))
            {
                return "TEXT";
            }
            if (type == typeof(bool))
            {
                return "BOOLEAN";
            }
            if (type == typeof(double) || type == typeof(float))
            {
                return "REAL";
            }
            if (type == typeof(DateTime))
            {
                return "DATETIME";
            }

            // Add more type mappings as needed
            throw new NotSupportedException($"Type '{type.Name}' is not supported.");
        }

        private async Task<HashSet<string>> GetColumnNamesFromDatabaseAsync(string tableName)
        {
            var columnNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var query = $"PRAGMA table_info({tableName})";

            await this.ExecuteQueryAsync(query, (reader, map) =>
            {
                columnNames.Add(reader.GetString(1)); // Column name is in the second column
            });

            return columnNames;
        }
    }
}