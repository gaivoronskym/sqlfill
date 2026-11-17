# SqlFill

SqlFill turns a logged SQL query and its parameter values into one SQL statement you can run.

ORMs and drivers log queries with placeholders and list the values separately. To rerun such a query in SSMS, DBeaver or `psql`, you normally have to replace every `@p0`, `@p1`, … by hand. SqlFill does it for you, writing each value correctly for your database.

**Input**, an NHibernate log line:

```text
SELECT * FROM Orders WHERE CustomerId = @p0 AND Status = @p1 AND Created >= @p2;@p0 = 42 [Type: Int32 (0:0:0)], @p1 = 'Open' [Type: String (4000:0:0)], @p2 = 2026-11-01T00:00:00 [Type: DateTime (0:0:0)]
```

**Output:**

```sql
SELECT * FROM Orders WHERE CustomerId = 42 AND Status = N'Open' AND Created >= '2026-11-01T00:00:00'
```

## Contents

- [Features](#features)
- [Install](#install)
- [Quick start](#quick-start)
- [Giving SqlFill its input](#giving-sqlfill-its-input)
- [Getting the result](#getting-the-result)
- [Options](#options)
- [Supported logs](#supported-logs)
- [Databases](#databases)
- [Keeping the placeholders: `--declare`](#keeping-the-placeholders---declare)
- [Laying out the SQL: `--reformat`](#laying-out-the-sql---reformat)
- [Checking values first: `--dry-run`](#checking-values-first---dry-run)
- [Running the query: `--exec`](#running-the-query---exec)
- [Following a log file: `watch`](#following-a-log-file-watch)
- [Default settings: `config`](#default-settings-config)
- [Security](#security)
- [Building and testing](#building-and-testing)
- [License](#license)

## Features

- Reads **NHibernate**, **EF Core** and **`sp_executesql`** (SQL Server Profiler / Extended Events) logs, and your own SQL with a list of values.
- Writes values for **SQL Server, PostgreSQL, MySQL, SQLite and Oracle**: quoting, `N'…'` strings, booleans, dates, GUIDs and binary.
- Takes input as an argument, from a pipe, from files or from the clipboard, and writes to the terminal, a pipe, a file or the clipboard.
- Highlights SQL in the terminal and prints plain SQL when piped, so it works in scripts.
- Never touches placeholders inside strings, quoted names or comments, and never mixes up `@p1` and `@p10`.
- Warns about placeholders with no value and values the SQL doesn't use.
- Optional extras: `DECLARE` mode, SQL layout, a dry-run table, running the query, and following a log file live.

## Install

SqlFill is a .NET tool and needs the [.NET 10 runtime](https://dotnet.microsoft.com/download) or newer.

It isn't published on NuGet.org yet. To install it from this repository, run these from the repository root:

```bash
dotnet pack src/SqlFill -c Release
```

```bash
dotnet tool install -g SqlFill --add-source src/SqlFill/nupkg
```

The `sqlfill` command is then available in any terminal. To remove it, run `dotnet tool uninstall -g SqlFill`. To update after pulling new code, pack again, uninstall, and install again.

To try it without installing:

```bash
dotnet run --project src/SqlFill -- --help
```

## Quick start

```bash
# Paste a log entry as an argument
sqlfill "SELECT * FROM Users WHERE Id = @p0;@p0 = 7 [Type: Int32 (0:0:0)]"

# Fill what you copied, and copy the SQL back to the clipboard
sqlfill --clip

# Interactive: paste entries one after another
sqlfill
```

In interactive mode, paste a log entry and press **Enter** on an empty line. Type `exit` or press **Ctrl+C** to quit. Add `--copy` to also copy each result to the clipboard.

## Giving SqlFill its input

| How | Example |
|---|---|
| As an argument | `sqlfill "<log entry>"` |
| From a pipe | `Get-Clipboard \| sqlfill` (PowerShell), `type log.txt \| sqlfill`, `cat log.txt \| sqlfill` |
| From the clipboard | `sqlfill --clip` |
| SQL and values separately | `sqlfill --sql "UPDATE T SET A = @a WHERE B = @b" --params "@a=N'x', @b=5"` |
| SQL from a pipe, values as an option | `cat query.sql \| sqlfill --params "@p0 = 1 [Type: Int32 (0:0:0)]"` |
| From files | `sqlfill --sql-file query.sql --params-file values.txt` |

- **Standard input:** use `-` in place of the argument or a file name to read from standard input.
- **Several entries at once:** pasted text can hold several log entries. Each one becomes its own query, and other log lines are skipped.
- **`--params` accepts three forms:**
  - an NHibernate list: `@p0 = 1 [Type: Int32 (0:0:0)], …`
  - an EF Core list: `@p0='1', @p1='x' (Size = 50)`
  - values you write yourself: `@p0=1, @p1=N'text', @p2=NULL`

  Values you write yourself are inserted exactly as written, so write them as SQL: put text in quotes.

## Getting the result

| Where | How |
|---|---|
| Terminal | The default. SQL is highlighted, and warnings appear underneath. |
| Pipe or redirect | Plain SQL only, e.g. `sqlfill --clip \| clip` or `sqlfill "<entry>" > query.sql` |
| File | `-o query.sql` |
| Clipboard | `-c` / `--copy`; `--clip` copies back automatically |

**Messages:** warnings and errors always go to standard error, so they never end up in your SQL.

**Exit codes:** SqlFill exits with `0` on success and `1` on an error, for example input it can't read or a missing value.

**Several queries:** when the input holds more than one query, each ends with `;` and they're separated by a blank line.

## Options

| Option | What it does |
|---|---|
| `-d`, `--dialect <name>` | The database the SQL is for: `mssql` (default), `postgres`, `mysql`, `sqlite`, `oracle` |
| `-f`, `--from <format>` | The kind of log: `auto` (default), `nhibernate`, `efcore`, `sp_executesql`, `params` |
| `--culture <name>` | How the log writes numbers and dates, e.g. `de-DE` when it shows `1,5` or `17.11.2026` |
| `--lenient` | Insert values SqlFill can't read as written (with a warning) instead of stopping |
| `--declare` | Keep the placeholders and put a `DECLARE` for each value above the query (SQL Server) |
| `-r`, `--reformat` | Lay the SQL out over several indented lines |
| `--color <mode>` | `auto` (default), `always` or `never`. `NO_COLOR` is respected |
| `-s`, `--sql <sql>` / `--sql-file <path>` | SQL with placeholders, given on its own |
| `-p`, `--params <text>` / `--params-file <path>` | The values for `--sql` |
| `--clip` | Read the input from the clipboard and copy the result back |
| `-c`, `--copy` | Copy the result to the clipboard |
| `-o`, `--output <path>` | Write the SQL to a file |
| `--dry-run` | Show each parameter and the value that will be inserted, instead of the SQL |
| `-x`, `--exec <connection>` | Run the SQL and show the results (see below) |
| `-y`, `--yes` | With `--exec`: run SQL that can change data without asking |
| `--max-rows <n>` | With `--exec`: the most rows to show per result (default 100) |
| `--timeout <seconds>` | With `--exec`: how long each query may take (default 30) |

Run `sqlfill --help`, `sqlfill watch --help` or `sqlfill config --help` for the full list.

## Supported logs

SqlFill recognises the log type automatically. Use `--from` only to force one.

**NHibernate** (`NHibernate.SQL` logger):

```text
2026-11-17 10:00:00,123 DEBUG NHibernate.SQL - SELECT ... WHERE Name = @p0;@p0 = 'Ann' [Type: String (4000:0:0)]
```

- The log prefix before the SQL (time, level, logger name) is removed.
- Batches (`command 0: …`, `command 1: …`) become one query each.
- The type always comes from the `[Type: …]` tag, never from the value, and commas or quotes inside values are handled.

**EF Core** (`Microsoft.EntityFrameworkCore.Database.Command`):

```text
info: 11/17/2026 10:00:00.000 RelationalEventId.CommandExecuted[20101] (Microsoft.EntityFrameworkCore.Database.Command)
      Executed DbCommand (2ms) [Parameters=[@__name_0='Ann' (Size = 4000)], CommandType='Text', CommandTimeout='30']
      SELECT [u].[Id] FROM [Users] AS [u] WHERE [u].[Name] = @__name_0
```

- **Values must be visible:** EF Core shows them only when sensitive data logging is on (`optionsBuilder.EnableSensitiveDataLogging()`). Otherwise the log shows `'?'` and SqlFill says so.
- **Types:** when EF Core gives no type, SqlFill guesses it from the value. A number with leading zeros, such as `'007'`, stays text.
- **Layout:** the logger's indentation is removed from the SQL.

**`sp_executesql`** (SQL Server Profiler, Extended Events, SSMS):

```text
exec sp_executesql N'SELECT * FROM Users WHERE Id = @id',N'@id int',@id=7
```

- The values are already SQL, so they're inserted as written; see [Security](#security).
- The declared types are used by `--declare`.

## Databases

How values are written for each database:

| Value | SQL Server | PostgreSQL | MySQL | SQLite | Oracle |
|---|---|---|---|---|---|
| Unicode text | `N'it''s'` | `'it''s'` | `'it''s'` (backslashes doubled) | `'it''s'` | `'it''s'` |
| Boolean | `1` / `0` | `TRUE` / `FALSE` | `TRUE` / `FALSE` | `1` / `0` | `1` / `0` |
| Date | `'20261117'` | `'2026-11-17'` | `'2026-11-17'` | `'2026-11-17'` | `DATE '2026-11-17'` |
| Date and time | `'2026-11-17T10:30:00.123'` | `'2026-11-17 10:30:00.123456'` | `'2026-11-17 10:30:00.123456'` | `'2026-11-17 10:30:00.1234567'` | `TIMESTAMP '2026-11-17 10:30:00'` |
| GUID | `'3f2504e0-…'` | `'3f2504e0-…'` | `'3f2504e0-…'` | `'3f2504e0-…'` | `HEXTORAW('E004253F…')` |
| Binary | `0x0A1B` | `'\x0A1B'::bytea` | `X'0A1B'` | `X'0A1B'` | `HEXTORAW('0A1B')` |

Some formats are chosen deliberately:
- **SQL Server dates** use a form the server reads the same way whatever its language or `DATEFORMAT` setting.
- **SQL Server `DATETIME`** gets 3 decimal places, because more would make SQL Server reject the conversion. `DATETIME2` gets 7.
- **Oracle GUIDs** use .NET's byte order, which is how NHibernate and EF Core store them as `RAW(16)`.

**Numbers and dates written in a local format:** SqlFill reads ISO format first, then this PC's regional format. If the log was written on a machine with different settings, say how with `--culture`, e.g. `--culture de-DE` for `1,5` and `17.11.2026`. When a value can't be read, SqlFill stops instead of guessing.

## Keeping the placeholders: `--declare`

`--declare` leaves the query as it is and declares each parameter above it, so you can change values in one place while debugging. It works for SQL Server only, because the other databases have no variables in plain SQL.

```bash
sqlfill --declare "<log entry>"
```

```sql
DECLARE @p0 INT = 42;
DECLARE @p1 NVARCHAR(4000) = N'Open';
DECLARE @p2 DATETIME = '2026-11-01T00:00:00';

SELECT * FROM Orders WHERE CustomerId = @p0 AND Status = @p1 AND Created >= @p2
```

Types come from the log: sizes, precision and scale from NHibernate and EF Core, and the declared types from `sp_executesql`.

## Laying out the SQL: `--reformat`

`-r` / `--reformat` lays the SQL out over several indented lines.

- **SQL Server:** uses Microsoft's own T-SQL formatter (ScriptDom). It removes comments, and SqlFill warns you when that happens.
- **Other databases, or SQL that formatter can't read:** a simple layout that only changes whitespace. Each clause starts a new line, `ON`/`AND`/`OR` are indented, and subqueries are indented further.

## Checking values first: `--dry-run`

`--dry-run` shows every parameter instead of the SQL: its type, the value as logged, the SQL value that will be inserted, and whether the SQL uses it.

```text
parameter  type      logged value          sql value              used
@p0        Int32     42                    42                     yes
@p1        String    'Open'                N'Open'                yes
@p2        DateTime  2026-11-01T00:00:00   '2026-11-01T00:00:00'  yes
```

On a terminal this is a table. When piped, it's tab-separated, so you can paste it into a spreadsheet.

## Running the query: `--exec`

`-x` / `--exec` runs the filled SQL and shows the results.

```bash
sqlfill --clip -x "Server=(localdb)\MSSQLLocalDB;Database=Shop;Integrated Security=true"
sqlfill --clip -d postgres -x env:SHOP_DB
```

- **Databases:** SQL Server, PostgreSQL, MySQL and SQLite, chosen with `--dialect`. Oracle isn't supported yet.
- **Keep connection strings out of your shell history:** `env:NAME` reads the connection string from an environment variable.
- **SQL that can change data asks first.** This covers `INSERT`, `UPDATE`, `DELETE`, `MERGE`, `CREATE`, `DROP`, `ALTER`, `TRUNCATE`, `EXEC`, `SELECT … INTO` and similar.
  - SqlFill shows the SQL and asks *"Run it on server / database? (y/N)"*. The default is no.
  - Without a terminal to ask on (scripts, piped input), it refuses unless you add `--yes`.
  - Words inside strings and comments don't count.
  - The check leans towards asking, so a few harmless queries ask too, for example ones that use the `REPLACE()` function.
- **Results:** shown as tables on a terminal, or tab-separated when piped. Up to `--max-rows` rows are shown per result, and the prompt shows only the server and database name, never the password.

## Following a log file: `watch`

`sqlfill watch` follows a log file and prints each new query, already filled in, as your application logs it.

```bash
sqlfill watch logs/app.log
sqlfill watch logs/app.log --from-start -d postgres --reformat
```

- **What it prints:** only new entries. Add `--from-start` to also fill what's already in the file. Lines that aren't queries are ignored, and multi-line EF Core entries are read as a whole.
- **When an entry can't be read**, SqlFill prints a warning and keeps watching.
- **Log rotation:** if the file is truncated or replaced, it starts again from the beginning of the new file.
- **Stopping:** press **Ctrl+C**.

## Default settings: `config`

Save the options you always use, so you don't have to type them:

```bash
sqlfill config set dialect postgres
sqlfill config set reformat true
sqlfill config show
sqlfill config unset reformat
sqlfill config reset
sqlfill config path
```

- **Settings you can save:** `dialect`, `from`, `culture`, `lenient`, `declare`, `reformat` and `color`. An option given on the command line always wins over a saved setting.
- **Where they're stored:** `%APPDATA%\sqlfill\config.json` on Windows, or `~/.config/sqlfill/config.json` on Linux and macOS. Set `SQLFILL_CONFIG` to use another file.

## Security

SQL logs often contain real data. SqlFill is built to handle it carefully:

- **Values can't become SQL code.**
  - Values from NHibernate and EF Core are always written as escaped literals, so a value like `x'; DROP TABLE T; --` stays a harmless string.
  - Values inserted as written (from `sp_executesql` and hand-written `--params`) must be exactly one SQL value: a number, a `'string'`, `NULL` or `0x…`. Anything else, such as `1; DROP TABLE Users`, is rejected.
  - With `--lenient`, a value that isn't a single SQL value is inserted as a quoted string.
- **The clipboard is used only when you ask:** `--clip` reads it, and `--clip` or `--copy` write to it. On Windows, copied text can be kept in clipboard history (Win+V) and synced to your other devices if cloud clipboard is on, so avoid `--copy` for sensitive data if those features are on.
- **Error messages don't repeat input values.** They name the parameter and the position instead.
- **`--exec` asks before changing data,** and connection strings can stay in environment variables (`env:NAME`).

## Building and testing

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```bash
dotnet build SqlFill.sln
dotnet test SqlFill.sln
```

The repository is laid out like this:

```text
src/SqlFill/          the tool
  Core/               SQL tokens, value formatting, placeholder replacement
  Parsing/            NHibernate, EF Core, sp_executesql and --params readers
  Output/             highlighting and layout
  Cli/                commands, terminal output, clipboard, settings, --exec, watch
tests/SqlFill.Tests/  xUnit tests
```

## License

[MIT](LICENSE)
