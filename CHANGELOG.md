# Changelog

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.0.0/), and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [14.1.1]

- 2026-12-15:
  - updated packages.
  - trusted publishing.
- 2026-12-03: updated packages.

## [14.1.0]

- 2026-11-29: data initialization aligned to the shared data services architecture (`Fusi.Api.DataServices` 0.2.0):
  - new `PythiaSeeder` (`Pythia.Sql.PgSql`): creates the database when missing (an existing empty database just gets the schema), and imports the dump files (`NNNNN_table.bin`) into it when it has no documents, in a **single transaction**, synchronizing identity sequences and updating statistics. Before, a failed import left partial data, which were then served as complete, and sequences were not synchronized. A database containing tables not belonging to Pythia is never changed. `PythiaSeeder` derives from `PgSqlDumpSeeder` (`Fusi.Api.DataServices.PgSql`), shared with the other services seeded from dumps, and `PythiaDataOptions` from `PgSqlDumpDataOptions`.
  - API: data are initialized in the background (`AddPythiaDataService` in `Pythia.Api.Services`), so that the API starts at once; until the data are ready, all the controllers return 503. Transient errors (e.g. the database not yet accepting connections) are retried. Stock user accounts are seeded once data are ready (`AddPythiaAccountSeeding`), as the dumps include the accounts tables.
  - API: new endpoints `api/data-services/status`, `health`, `health/data`.
  - settings: new `Data` options (`EnableAutoInitialization`, `InitializationDelaySeconds`, `InitializationRetryCount`, `InitializationRetryDelaySeconds`, `StopOnInitializationFailure`). `DatabaseName`, `Data:SourceDir` and `SeedDelay` (used when `Data:InitializationDelaySeconds` is not set) work as before.
  - ⚠️ `HostSeedExtensions.SeedAsync` is obsolete (it still works as before).
  - CLI: new commands `import-dump` (the same seeding used by the API, with `--force`) and `info` (exit code 0=ready, 3=not ready).
  - new test project `Pythia.Api.Services.Test`, and tests for `PythiaSeeder`.

## [14.0.0]

- 2026-11-14: ⚠️ upgraded to .NET 11. Note that Entity Framework Core related packages are not yet updated as we wait for the PostgreSQL provider to be released.

## [13.0.0]

- 2026-10-22:
  - updated packages.
  - ⚠️ **search query language and its SQL translation** were revised (grammar `Pythia.Core/Assets/pythia.g4` and its generated parser, now generated with ANTLR 4.13.1 to match the runtime; `Pythia.Sql`; `Pythia.Sql.PgSql`). The documentation (pythia-doc `query.md`, `query-samples.md`, `sql.md`, and their copies in `docs`) was updated accordingly. **To update an existing database** run `add-performance-indexes.sql` on it, which now also adds a positional index and statistics on expressions, drops the indexes on positions alone, and replaces the database functions (then run `ANALYZE`).
    - fixed **wrong results**:
      - chains of location operators lost the conditions of their intermediate operands: the SQL builder recognized a nested location expression as its first table, so that e.g. `(A LALIGN B) AFTER C` was executed as `A AFTER C`, and in `A BEFORE B BEFORE C` the condition on B was dropped. Any operand is now used as a whole.
      - the `s` argument of location operators (same structure for both spans) was validated but never applied.
      - the total count of results with location operators counted a span once for each matching span of the right operand (e.g. 12,564 results for 12,301 distinct foreign words), so that it was inconsistent with the results, which were distinct.
      - document filters: non-privileged document attributes connected by `AND` were required to be found in the same attribute row, so that e.g. `@[category="poetry"] AND [date-value="-54"];` never matched any document.
      - document filters: `id` was not handled as a privileged attribute, so that `@[id="1"];` searched for a document attribute named `id`, and never matched; `date_value` with `=` or `<>` produced a SQL error.
      - logical operators had the same precedence and were evaluated from left to right in the text section, so that `A OR B AND C` meant `(A OR B) AND C`, while in the document section the SQL precedence applied, i.e. `A OR (B AND C)`. Now in both sections `AND` and `AND NOT` bind tighter than `OR` (and `OR NOT`), which binds tighter than location operators.
      - `OR NOT` in the text section was executed as `OR`. It is now a syntax error, as it would match any span not matching its right operand (it is still allowed for documents).
      - structure pairs with an operator ignored their name and operator, and used their value as the structure type: e.g. `[$name^="fp"]` searched for structures of type `fp`, and `[$l="5"]` for structures of type `5`. Now `$name` refers to the type of structures, and any other name to the attribute of structures (privileged or not): e.g. `[$value="pro tempore"]` finds the structures with value `pro tempore`, and `[$l="5"]` the structures with an attribute `l` equal to `5`. `[$NAME]` alone still means any structure of type `NAME`.
      - the structure attribute prefix `_` (e.g. `[$fp-lat] AND [_value="pro tempore"]`) referred to the structure pair preceding it in the query text, whatever its position in the expression. `_ATTR` (and `$_ATTR`, as generated by the query builder of the Pythia frontend) is now just a legacy alias of `$ATTR`, with the same results for its documented usage.
      - any text after a complete query was silently ignored (e.g. in `[value="a"] [value="b"]` only the first pair was searched), and invalid characters were silently dropped. Both are now syntax errors.
      - the names of location arguments (`n`, `m`, `s`, `ns`, `ms`, `ne`, `me`) were keywords, so that attributes and corpora with these names could not be searched (e.g. `[n]` was a syntax error).
      - `?=` (wildcards): `%` and `_` in the value acted as wildcards, rather than being literals.
      - values compared with `=` or `<>` and including backslashes were altered by `LIKE` escapes, so that they never matched.
      - literal filters were not applied to `<>`, as documented in `ILiteralFilter`, while they were applied to any attribute, including e.g. structure values and non-privileged attributes (so that e.g. an Italian filter removed the space from `pro tempore`). They are now applied only to the value of tokens with `=`, `<>`, `*=`, `^=`, `$=`, and to the literal parts of `?=` values.
      - corpus IDs were lowercased and then compared case-sensitively, so that corpora with uppercase letters in their IDs never matched. They are now compared case-insensitively, and IDs which are not identifiers can be quoted (e.g. `@@"2024.acts";`).
      - custom sort fields: document attributes produced invalid SQL; and any sort field not in the selected columns made the query fail, as it was a `SELECT DISTINCT`. Results with equal sort values are now sorted by span ID, so that paging is deterministic.
    - fixed **SQL injection** vulnerabilities: the values of numeric comparisons (e.g. `[length>"0 OR TRUE"]`), of document IDs, and of structure types were inserted into SQL as they were; also, newlines in values could end the SQL comments including them. Numeric values are now validated and normalized, and all the other values are SQL string literals.
    - ⚠️ semantic changes:
      - location operators are now **right-associative**: `A BEFORE B BEFORE C` means `A BEFORE (B BEFORE C)`, as described in the documentation.
      - `s` is now allowed with negated location operators: e.g. `[value="sic"] NOT NEAR(m=3,s=l) [value="mater"]` finds `sic` when there is no `mater` within 3 tokens in its verse.
      - regular expressions (`~=`) are now case-insensitive, like all the other textual comparisons.
      - `=` and `<>` with numeric privileged attributes (`p1`, `p2`, `index`, `length`, `lemma_id`, `word_id`, and document `id` and `date_value`) compare numbers, and require numeric values; any other textual operator is rejected for them.
    - errors: lexical errors now throw a `PythiaQueryException` like syntax errors, and all the query exceptions have their position (`Line`, `Column`, `Index`, `Length`). Location operators reject unknown, repeated, out of range, or invalid arguments (e.g. `NEAR(ns=1)`, `NEAR(m=1,m=2)`, `NEAR(s=1)`).
    - **performance** (timings measured on a database with 1.5 million spans):
      - location operators are now translated into `EXISTS` (or `NOT EXISTS`) subqueries with conditions on positions, which can use indexes, rather than joins calling PL/pgSQL functions for each pair of spans. For instance, `[lemma="ritenere"] BEFORE(m=3,s=snt) [verbform="part"]` went from 45 to 0.3 seconds, `[pos="ADJ"] NEAR(m=3,s=snt) [lemma="sindaco"]` from 37 to 0.04 seconds, and `[value="il"] AFTER(m=0) [value="di"]` and `[language<>"ita"] NEAR(m=3,s=snt) [language<>"ita"]` from more than 2 minutes (timeout) to 0.05 and 0.17 seconds. Overall, of 142 test queries (including all the translations of the Minerva simple search, and stress queries combining frequent words), 127 run in less than 0.5 seconds, and only 2 extreme ones (like all the nouns near any verb) in more than 2 seconds (8 at most), with no timeout.
      - pairs referring to the same span (connected by `AND`, `AND NOT`, `OR`) are combined into a single condition, rather than intersecting or uniting their sets of spans.
      - the result is materialized before being sorted and paged: else the database could scan a whole index sorted by value hoping to find the first results early (e.g. a page of `[value="il"] LALIGN(m=0) [$snt]` went from 47 to 0.03 seconds).
      - fuzzy matching (`%=`) uses the trigram `%` operator, which can use trigram indexes, when the requested treshold is not lower than 0.3 (the `pg_trgm.similarity_threshold` now set for search connections): e.g. `[value%="periculum:0.5"]` went from 1.3 to 0.03 seconds.
      - removed `DISTINCT` from the queries of each pair; documents and corpora filters are evaluated once, in a CTE, and applied as an array of document IDs, which (unlike a subquery) does not let the database find the spans of right operands of location operators by document rather than by position (e.g. a query with documents filters went from 10 to 0.3 seconds). Right operands of location operators are not filtered by documents, as they are in the same document of their left operand.
      - structures including other spans (`s`, `INSIDE`, `OVERLAPS`) are searched only among those starting within the maximum length of their spans, rather than among all the structures of the document (e.g. the `s=snt` condition went from doubling the time of a query to adding almost nothing).
      - added statistics on `LOWER(value)`, `LOWER(lemma)`, `LOWER(pos)` and `LOWER(language)` of spans, so that the database correctly estimates the count of spans matching a pair (e.g. 300,000 nouns rather than 7,000), and chooses plans fit for frequent values.
      - dropped the indexes on positions alone (`span_p1_idx`, `span_p2_idx`): positions are meaningful only within a document, and these indexes misled the planner into scanning positions of all the documents.
      - added index `span_type_document_p2_p1_idx` (positions by end).
      - the database functions (`pyt_is_numeric`, `pyt_is_near_within`, etc.) are now plain SQL expressions which can be inlined, rather than PL/pgSQL functions: `pyt_is_numeric` used an exception handler for each value, and some location functions looped on positions. Their results are unchanged, except that `pyt_is_numeric` no longer accepts the special values accepted by PostgreSQL numbers, like `NaN`.
    - ⚠️ API changes: `SqlPythiaPairListener`, `SqlPythiaQueryListener`, `SqlPythiaListenerState`, `ListenerSetState`, `QuerySetPair`, `LocationHelper`, and `LocationState` were replaced by `SqlPythiaTranslator`; `SqlQueryBuilder` has a new static `Parse` method; `ThrowingLexerErrorListener` was added to `Pythia.Core.Query`; unused resource strings were removed. The grammar labels for alternatives changed (`teAnd`, `teOr`, `deParen`, `dePair`, `deAnd`, `deOr`), and `locArg` replaces `locnArg` and `locsArg`.
    - tests: added `QuerySemanticsTest`, which compares the results of each query type with those of an independent SQL definition, also checking that counts and results are consistent; the test database is now recreated at each test run, so that it always reflects the current schema; the test data include corpora.
- 2026-10-16:
  - updated packages.
  - ⚠️ API: added the `Reader:IsFullTextDisabled` setting (env `READER__ISFULLTEXTDISABLED`, default `false`; new `ReaderOptions` in `Pythia.Api.Services`), to prevent the API from serving the whole text of documents, e.g. for copyright reasons. When true (except for admins): `documents/{id}/text`, `documents/{id}/map` and `documents/{id}/path/{path}` return 403; documents are always returned without their content; and `documents/{id}/range/{start}/{end}` returns 403 when the picked context would include the whole map of the document (also for any range wider than the map). `TextPiece` now exposes the picked source range (`StartIndex`, `EndIndex`, `IncludesWholeMap`), set by `XmlTextPicker`.
  - ⚠️ API: write endpoints now require authentication. Corpora (`POST api/corpora`, `PUT api/corpora/{id}/add`, `PUT api/corpora/{id}/del`, `DELETE api/corpora/{id}`) can be changed by any authenticated user, but only when the corpus does not exist yet or belongs to the user, or when the user is an admin (matching the frontend rule). An admin editing a corpus no more takes its ownership, and corpora created by adding documents by filter now belong to the current user rather than to nobody. Documents (`POST api/documents`, `DELETE api/documents/{id}`) can be changed only by admins. In the base controllers, a denied change now returns 403 rather than 401 (which clients may take as an expired login).
  - API: added the `SearchExport:MaxRows` setting (env `SEARCHEXPORT__MAXROWS`, new `SearchExportOptions` in `Pythia.Api.Services`): the maximum number of rows exported by a single search CSV export request. Its default is 0 (unlimited), as this API is mostly used internally; set it when the API is public.
  - API: forwarded headers from reverse proxies are trusted only for localhost and for the proxies listed in the new `ForwardedHeaders:KnownProxies` (IP addresses) and `ForwardedHeaders:KnownNetworks` (CIDR) settings. Before, they were configured without any known proxy, so that behind a proxy in a Docker host all the anonymous requests had the same IP address, and shared the same rate limit quota.
  - API rate limiter: the rate limit exceeded email notification is sent at most once every 30 minutes, rather than once for each rejected request (which also delayed the 429 response); the 429 response has a `Retry-After` header; rejections log the client key and path.
  - README: added a guide for server settings, including rate limiting behind a reverse proxy.
  - `XmlTextPicker`: a hit element without a namespace prefix (e.g. `<hi rend="hit"></hi>`) was never used, so that the hit escapes were left in the text. Now the hit element is always used when specified (with both hit escapes), created in the namespace of the element containing the hit.
  - `XmlTextPicker.PickContext`: a context whose first and last nodes were on different levels of the map (e.g. a range wider than the map, or ending in a node nested inside another one) was not well-formed, so that rendering it failed with a 500 error; now both nodes are aligned to the outermost one, or to siblings under their nearest common ancestor. Hit markers falling outside the picked nodes are now placed inside their content, rather than outside the root element. Also, adding the default namespace to the picked fragment shifted the offsets of all the map nodes by a fragment-relative amount, corrupting the map.
  - fixed bugs in `Corpus.*` and `Pythia.Api*`:
    - `XmlTextPicker.PickContext`: when the hit was inside the last node of the document map in document order (e.g. the last paragraph or verse), no node was found as the start of the context, and the **whole document text** was returned instead of the context. This also defeated restricting users to reading search results in their context only. Now the context is the deepest node including the hit (widened to the ancestor including its end if needed); a range outside the map returns nothing (404) rather than the whole text; hit markers are clamped to the picked text, rather than throwing when the hit extends beyond it.
    - `DocumentReader` and `ReaderController` (map, path and range endpoints): reading a document having several attributes with the same name (e.g. multiple authors) failed with a 500 error, because attributes were converted into a dictionary with duplicate keys. Now the first value of each name is passed to text mappers (see the new `DocumentReader.GetMapperAttributes`). Also, a missing document text or map now returns 404 rather than 500.
    - `ReaderController`: document maps were cached forever, so that the cache grew indefinitely and reindexed documents kept their old map; they now expire after 30 minutes of inactivity.
    - `SearchController` CSV export: the export task was started with `Task.Factory.StartNew` on an async lambda, so that only its first part was awaited; the response writers could then be disposed while the export was still writing, truncating the export or failing. Also, the export now uses the same literal filters and sort fields of the search endpoint, so that exported results are the same of the search results. Search errors are now logged.
    - `SqlCorpusRepository`:
      - `GetDocuments` and corpus changes by filter: a filter with both corpus ID and corpus ID prefix produced invalid SQL (missing `AND`).
      - `GetAttributeNames`: a name filter produced invalid SQL (`WHERE WHERE`).
      - `GetProfiles`: a filter with both ID and prefix bound both values to the same `@id` parameter, so that one of them was used for both conditions.
      - `AddAttribute` with `unique`: the deletion of the existing attributes referenced an undefined parameter (`@document_id` rather than `@target_id`), outside the transaction, and always on `document_attribute` regardless of the target, so that it always failed.
      - `AddDocument` updating attributes: when the updated document had no more attributes, its old attributes were not removed (e.g. reindexing a document whose metadata were all removed kept the stale ones).
    - `RamCorpusRepository` (used for testing): getting a document or profile without its content cleared the content of the stored object itself; `AddAttribute` now also accepts the `document` target name used by SQL repositories.
    - `CorpusControllerBase`: `noDocumentIds` was ignored when getting a corpus; corpora `counts` was inverted, returning documents IDs when counts were requested and vice versa (the frontend corpus list now requests counts); some bad requests did not return the model state errors.
    - `CorpusBindingModel`: the corpus ID pattern `[.-_a-zA-Z0-9]` was a range from `.` to `_` rather than a set, so that IDs with `-` were rejected while IDs with characters like `/`, `:`, `?` or `@` were accepted.
    - `DocumentBindingModel`: a document without sort key failed to be saved (the sort key column is not nullable).
    - Pythia `AttributeFilterBindingModel` (`api/attributes`): structure and token attribute types targeted non-existent tables (`structure_attribute`, `occurrence_attribute`); in Pythia they are both span attributes. Invalid types are now rejected with 400 rather than failing with 500, and page number defaults to 1.
    - Pythia `CorpusController` and `DocumentController`: delete endpoints discarded the result of the base controller (e.g. an unauthorized result).
    - `StandardPythiaFactoryProvider` and `StandardQueryPythiaFactoryProvider`: these singleton services were not thread-safe, so that concurrent requests could corrupt their factories cache; also, factories were cached by profile hash code, so that a hash collision returned the factory of another profile.
    - `HostSeedExtensions`: the database seeding retry policy was a sync policy wrapping an async operation, so that failures (e.g. database server not yet available) were never retried. Also, the seed delay no longer blocks the thread.
    - API `Program`: the rate limiter ran before authentication, so that its partitions were always by IP address rather than by user name as intended; its rejection response is now marked as JSON, and its partition key is logged as debug rather than information.
    - `RendererHelper.WrapHitsInTags`: tags with attribute values containing `/` (e.g. URLs) were not recognized, so that the next tag was matched instead, corrupting the output.
    - `XmlTailFixer.GetTail`: a closing tag without its opening tag (as typical of a text fragment) threw an exception.
    - `FileSourceCollector`: in recursive mode, subdirectories were searched using their name as the file mask, rather than the original mask.
    - `XsltTextRenderer`: a text wrapped in the script root element was reformatted (indented), altering its whitespace.
  - fixed bugs in the indexing pipeline. **Reindex** the affected documents to apply them:
    - `XmlAttributeMappingSet` (`attribute-parser.xml`): mappings allowing multiple values (`name+=...`) got only the value of the first matching node rather than all of them; single-valued mappings with a pattern stopped at the first node even when it did not match the pattern, rather than at the first valid match.
    - `TeiTextFilter`: a `teiHeader` element with attributes was not removed, so that its text was indexed.

## [12.1.1]

- 2026-10-14:
  - updated packages.
  - word index building performance: words and lemmata are now fetched with a single streamed query each, rather than by pages. Each page re-executed the whole grouping query on all the tokens, so that the cost grew with the square of the corpus size (e.g. with 2 million tokens about 3,700 executions of a 1.7 seconds query, i.e. about 1h45' only to fetch words; now 1.7 seconds). Also, words and lemmata are inserted in batches of 10,000 with a single `COPY` each, and the indexing connections get more memory for grouping (new `ConfigureConnectionForIndexing` virtual method).
  - word index building: clearing the word index failed with a timeout on large corpora, as its update of all the spans had no command timeout (the default being 30 seconds).
  - word index building performance: spans are now rewritten at most once, rather than three times (clearing their word and lemma IDs, setting word IDs, setting lemma IDs). Rewriting spans was the most expensive part of the build, as each rewritten span updates all the span indexes. Now word and lemma IDs are set together after inserting words and lemmata, and only for the spans whose IDs change; also, words and lemmata are inserted in a fixed order, so that rebuilding the index for unchanged tokens assigns the same IDs, and rewrites no span. Span FK constraints to words and lemmata are now added back as `NOT VALID` when clearing the index, and validated at the end of the build. On a database with 1.4 million tokens, the build went from about 9 minutes to about 4, and to about 1.5 when rebuilding with the same options.
  - `docker-compose.yml`: added customizable PostgreSQL settings: `random_page_cost` (default 1.1, for SSDs; set `PG_RANDOM_PAGE_COST`) and the container shared memory size (default 256MB; set `PG_SHM_SIZE`), to avoid error 53100 with parallel queries and index builds.
  - `buildnpub.ps1`: fixed the path of `Pythia.Tagger.LiteDB` project, which was not packed.
  - fixed bugs in `SqlIndexRepository` and its dependencies. **Rebuild the word index** (`index-w`) to apply the word index fixes to existing databases:
    - word index: tokens having any of the excluded span attributes (`-n`) were not excluded from words and lemmata, because the exclusion subquery joined `span_attribute.id` (rather than `span_attribute.span_id`) with `span.id`. As a result, excluded tokens produced spurious words and lemmata, and inflated their counts; conversely, tokens could be randomly excluded when their ID happened to match the ID of an excluded attribute.
    - word index: building failed with a SQL type error when the privileged `date_value` attribute was not binned (i.e. not specified in `-c`), because its numeric values were not converted to text.
    - word index: attribute names and values in word/lemma counts were stored and matched with `LIKE` escapes, so that e.g. `date_value` was stored as `date\_value` (and thus never found when getting token counts), and any document attribute name or value with `_` or `%` failed to match.
    - word index: in numeric bins the maximum value was always excluded, so that documents having it (e.g. the latest date) were never counted, and with a single document or a single value no count at all was produced. Now the last bin includes its maximum value (see the new `DocumentPair.IsMaxIncluded` property). Also, bin boundaries are no more rounded to 2 decimals when matching values.
    - word index: minimum and maximum values of non-privileged numeric attributes were compared as strings (so that e.g. `"10"` < `"9"`), producing wrong bins.
    - word index: lemmata were paged with an ordering which was not unique, so that lemmata sharing the same value but with different POS or language could be skipped or duplicated across pages.
    - word index: cancellation was not honored between pages and steps.
    - `EnumerateSpans`: a filter with more than one attribute never matched any span, as all the attributes were required to be found in the same attribute row.
    - `AddSpanAttributes`, `DeleteSpanAttributes`: the attribute was added to (or deleted from) all the spans in the range, including non-token spans like sentences, rather than only tokens.
    - `DeleteSpanAttributes`: failed with a SQL syntax error when no tokens were in the range, or no names were specified; and names with `_` or `%` were not matched.
    - `GetStatistics`: the `span_tok_attribute_count_ratio` statistic was never calculated.
    - `GetWords`, `GetLemmata`: paging was not deterministic when sorting by values or counts having ties (an ID tiebreaker was added); also removed a duplicated POS filter clause in words query.
    - search: regular expression patterns (`~=`) were altered by escaping, so that e.g. `\d` became `\\d`, matching a literal backslash; similarly, fuzzy matching (`%=`) values were altered by `LIKE` escapes.
  - revised the PostgreSQL schema indexes (`Corpus.Sql.PgSql` and `Pythia.Sql.PgSql` `Schema.pgsql`) so that all the query scenarios can use indexes, favoring speed over size. **To update an existing database** run `add-performance-indexes.sql` on it (`psql -d pythia -f add-performance-indexes.sql`): this script is now generated from the schema files, can be run any number of times, builds indexes concurrently, and drops the superseded ones. New or changed indexes cover:
    - search on privileged span attributes: case-insensitive equality and prefix (`text_pattern_ops`) on value and lemma; POS, language, `lemma_id`, length; trigram indexes for wildcards on lemma and for regular expressions on value, lemma and text.
    - search on non-privileged span attributes (`EXISTS` subqueries): case-insensitive name and value lookups from the attribute side and from the span side; trigram index on values.
    - search on documents: case-insensitive equality on author, title, source, profile and sort key; document attributes by case-insensitive name and value; documents of a corpus.
    - spans by document (also needed by cascaded deletes of documents), spans at a position, and positions from character indexes.
    - words and lemmata lists: sorted paging by value, reversed value and count (with ID tiebreaker); prefix and suffix searches (`varchar_pattern_ops`); other wildcards (trigram); value length; words of a lemma.
    - word and lemma counts: index-only scans (count included).
    - documents lists: sorted paging for each sort order and direction; trigram indexes for author, title, source and attribute values filters; profile (also needed by the FK).
    - the `pg_trgm` extension is now also created by the corpus schema, with `IF NOT EXISTS`.
- 2026-10-08:
  - updated packages.
  - migrated tests to MTP.
- 2026-09-01: increase context size limit to 20 (from 10).

## [12.0.4]

- 2026-08-31: updated packages.
- 2026-08-27: updated packages.
- 2026-08-20: updated packages.

## [12.0.3]

- 2026-07-10: updated packages and package build script.
- 2026-07-09:
  - added `Overrides` option to `UdpTokenFilter` to let markup-derived data (e.g. TEI `abbr` elements) override the POS tagger's UPOS/XPOS/Feats for tokens whose matched UDP token range falls into a set of ranges collected elsewhere in the pipeline (e.g. via `XmlLocalTagListTextFilter`). When an override applies, it wins over both the `PreservedTags` policy and multiword-token reconciliation.
  - added `DataKey` option to `XmlLocalTagListTextFilter` so multiple instances can collect different tag sets into different context data keys (defaults to the existing `xml-local-tag-list` key when unset, so this is not a breaking change).

To use this new feature:

1. add to your pipeline an `XmlLocalTagListTextFilter` to collect ranges for each XML element you want to use as a POS override. For instance:

    ```json
    "TextFilters": [
      {
        "Id": "text-filter.xml-local-tag-list",
        "Options": {
          "Names": ["abbr"],
          "DataKey": "abbr-ranges"
        }
      }
    ]
    ```

>This collects the ranges of all `<abbr>` elements in the document and stores them in the context data under the key `abbr-ranges`.

2. add to your UDP token filter as many `overrides` properties as required, each with a name equal to the DataKey property value of the corresponding text filter, e.g.:

    ```json
    {
      "Id": "token-filter.udp",
      "Options": {
        "Overrides": {
            "abbr-ranges": {
                "upos": "X",
                "feats": {
                    "Abbr": "Yes"
                }
            }
          },            
      }
    }
    ```

>This overrides abbreviations tokens (in TEI `<abbr>` elements) so that their POS tag is `X` and they have an `Abbr=Yes` feature.

- 2026-07-08:
  - updated packages.
  - added more docs.

## [12.0.2] - 2026-06-27

- 2026-06-27: updated packages.
- 2026-06-24: added `XmlEntityResolverTextFilter` to resolve XML entities.
- 2026-06-21: updated packages.
- 2026-06-07: updated packages.

## [12.0.1] - 2026-05-27

- 2026-05-27: updated packages.
- 2026-04-22:
  - updated packages.
  - added Italian filter to `MorphitConverter` so filtered words from the index can be properly matched with filtered words from Morph-It!.
- 2026-04-21: updated packages.
- 2026-02-24:
  - configure long-running queries to avoid errors.
  - refactored solution to use centralized versioning via `Directory.Build.props` bumping all versions to 12.
- 2026-02-23:
  - updated packages.
  - removed legacy stub for Blazor demo.
- 2026-01-19: updated packages.
- 2026-01-09:
  - updated packages for API.
  - published updated packages to NuGet.
- 2026-01-06: fix to export search command paging size (in CLI and API).
- 2025-12-21: added more options to index checker.
- 2025-12-20: improved `XmlStructureParser` to replace `RemovedAttributes` setting with `OverriddenAttributes` to allow not only removing but also overriding and adding attributes according to the ghost structure detected.
- 2025-12-19:
  - updated packages.
  - added language parameter to build word index command.
  - added ignore POS mismatches to word index check command.
- 2025-12-18:
  - updated packages.
  - added whitelist to word checker.
  - added result code to the result of word checker.

## [6.0.0] - 2025-11-24

- 2025-11-24: ⚠️ upgraded to NET 10.
- 2025-11-21: ⚠️ refactor word index building for word counts (previous version is in release 5.1.4). The calculation of word counts needed to be refactored to improve performance and remove potential racing issues. Rather than millions of queries, use a bulk, longer query.
- 2025-11-16:
  - refactored documentation.
  - fixes to custom sort options in terms query builder.
  - changed default sort order to `value, sort_key, p1` (was `sort_key, p1`).
- 2025-09-29: updated packages.
- 2025-09-17: updated packages.
- 2025-09-08: updated packages.
- 2025-07-29: updated packages.
- 2025-07-23: added `ExtendedPos` option to `UdpTokenFilter` to append XPOS to UPOS (separating them with a dot) if requested.
- 2025-07-22: fix to matched token location in `UdpTokenFilter`.
- 2025-07-20:
  - updated default UDP model version.
  - improvement: `UdpTokenFilter` can now deal with multiword tokens like `della` = `di` + `la`.
  - improvement: avoid UDP plugin overriding a token already tagged as `PROPN` or `ABBR` (or other tags, as defined by the `PreservedTags` option) when UDP classified it in another way. This is not affecting the usual pipeline, where ghost structures are detected after token filtering, but it might be useful when other filters precede the UDP one.
  - updated packages.

The UDP token filter is used to get POS data from an UDPipe service and inject it into the token being processed. A corner case here is represented by multiword tokens like Italian "della" = "di" + "la".
For instance, consider this Italian sentence: "Questo è della casa.". The POS tagger analyzes this as follows:

| id  | form   | lemma  | UPos  | XPos | Feats                                                     | Head | DepRel | Deps | Misc                            |
| --- | ------ | ------ | ----- | ---- | --------------------------------------------------------- | ---- | ------ | ---- | ------------------------------- |
| 1   | Questo | questo | PRON  | PD   | Gender=Masc\|Number=Sing\|PronType=Dem                    | 5    | nsubj  | -    | TokenRange=0:6                  |
| 2   | è      | essere | AUX   | VA   | Mood=Ind\|Number=Sing\|Person=3\|Tense=Pres\|VerbForm=Fin | 5    | cop    | -    | TokenRange=7:8                  |
| 3-4 | della  | -      | -     | -    | -                                                         | -    | -      |      | TokenRange=9:14                 |
| 3   | di     | di     | ADP   | E    | -                                                         | 5    | case   | -    | -                               |
| 4   | la     | il     | DET   | RD   | Definite=Def\|Gender=Fem\|Number=Sing\|PronType=Art       | 5    | det    | -    | -                               |
| 5   | casa   | casa   | NOUN  | S    | Gender=Fem\|Number=Sing                                   | 0    | root   | -    | SpaceAfter=No\|TokenRange=15:19 |
| 6   | .      | .      | PUNCT | FS   | -                                                         | 5    | punct  | -    | SpaceAfter=No\|TokenRange=19:20 |

Here `della` is the multiword token (tokens 3-4) and its children (3 and 4) follow it.

Now, in Pythia we need to get POS data for the single `della` token. Filters applied to this token know only about it; `di` and `la` are 'artifacts' from the POS tagger, while here we need to represent all the data on top of the original text, where only `della` exists.

The filter has now been improved to:

1. detect the multiword token (`della`);
2. collect its "children" tokens (`di` and `la`);
3. lookup the configuration provided in filter options to inject specific POS data into the token being processed depending on its children.

>Note that the old implementation relied on token objects references as got from the UDPipe library. Yet, it seems that in such corner cases token instances are reused, so that identifying them by object reference led to isses. This undocumented detail of the UDPipe library had a cascading effect, causing issues in POS tagging.

In most cases, we need to POS-tag the form as it appears on the text (like `della`) rather than its analysis (`di` + `la`), because we are here focusing on a text-based search which must reflect the document's text. Compare for instance the Morph-It list of Italian inflected forms, where POS tags are designed to fit this specific language, and forms like `della` are at the same level as words like `di` or `la`. In this case, the POS tag is `ART-F:s`, meaning article, feminine, singular.

In the same way, here for each typology of such composite forms we must decide which subset of POS data from its components should make their way into the POS tag of the surface form `della`:

- `di`: `ADP.E` (preposition)
- `la`: `DET.RD` (determinative, definite article), with additional features: `Def`, `Fem`, `Sing`, `Art`.

Here we will typically let the morphologically and syntactically richer component prevail, so that we treat the whole form `della` just like a `DET.RD`, ignoring its composite origin. Anyway, the decision will vary accoring to the typology of composition in the various forms presenting multi-word tokens. So, we need a generalized and configurable strategy to deal with them.

To provide a generic, reusable configuration to build a new lemma and tag by variously collecting data from the children tokens, you can use the `Multiwords` option in the filter configuration object. See unit tests for an example. In the case of `della`, the configuration tells the filter to match tokens `ADP.E` followed by `DET.RO`, and provide the token's value as the lemma (which is the default behavior), plus UPOS, XPOS and features from the second token (`la`). Here is how the corresponding JSON configuration object would appear:

```json
{
  "Id": "token-filter.udp",
  "Options": {
    "Props": 43,
    "Language": "",
    "Multiwords": [
      {
        "MinCount": 2,
        "MaxCount": 2,
        "Tokens": [
          {
            "Upos": "ADP",
            "Xpos": "E"
          },
          {
            "Upos": "DET",
            "Xpos": "RD"
          }
        ],
        "Target": {
          "Upos": "DET",
          "Xpos": "RD",
          "Feats": {
            "*": "2"
          }
        }
      }
    ]
  }
},
```

This matches any 2-tokens multiword token having `ADP.E` for its first token and `DET.RD` as its second one. We might also add `Feats` to the filters, but that's not required here. The resulting tag for `della` is `DET.RD` and its `Feats` are copied from all the features of the second token. The lemma is just equal to the token's value (`della`), as this is the default when `Lemma` is not specified.

- 2025-07-09:
  - updated packages.
  - fixed test.
- 2025-06-24:
  - refactored tagger. This is not yet in use, but it will be leveraged for checking the index of lemmata.
  - fix to `SqlIndexRepository.InsertWordsAsync`: the method was assigning a `word_id` FK also to those token spans excluded by POS or attributes. The fixed logic is now in `AssignWordIdsAsync`. The same fix was also applied to `InsertLemmataAsync`.
- 2025-06-15: added to `SqlPythiaPairListener` support for `lemma_id` and `word_id` in search, also building a specific SQL for privileged attributes which are numeric. Now you can make queries like `[lemma_id="5"]`, which will be useful for querying the spans of an index entry.
- 2025-06-14:
  - updated packages.
  - fixed test data. Note that corpus data for test `ValueEqChommodaInCorpus_1` are still missing, so the test will fail. This is because the corpus data are not set in the asset sql used to seed the test database.

## [5.1.3] - 2025-06-03

- 2025-06-03: updated packages.

## [5.1.2] - 2025-02-10

- 2025-02-10: changed backup order in write bulk command. This reflects the new dependencies after adding pos to lemma. In fact, it does not change anything for writing, but it can be useful to have the correct sequence for restoring. This was required because altering the table on an existing database produced a different binary footprint, which is not compatible with the newly created database (where the additional field is there since the table creation, rather than added later) on restore on another machine. In this case, the procedure to avoid recreating the database was backing up the old database and restoring it into a newly created one (via `create-db`). This requires a custom dump format and a different restore type as we need to restore data only, rather than also the schema, e.g.:

```sh
pg_dump -U postgres -d pythia -Fc -f pythia.dump

./pythia create-db -d test

pg_restore -U postgres -d test -Fc --data-only --table app_role pythia.dump
pg_restore -U postgres -d test -Fc --data-only --table app_role_claim pythia.dump
pg_restore -U postgres -d test -Fc --data-only --table app_user pythia.dump
pg_restore -U postgres -d test -Fc --data-only --table app_user_claim pythia.dump
pg_restore -U postgres -d test -Fc --data-only --table app_user_login pythia.dump
pg_restore -U postgres -d test -Fc --data-only --table app_user_role pythia.dump
pg_restore -U postgres -d test -Fc --data-only --table app_user_token pythia.dump
pg_restore -U postgres -d test -Fc --data-only --table profile pythia.dump
pg_restore -U postgres -d test -Fc --data-only --table document pythia.dump
pg_restore -U postgres -d test -Fc --data-only --table document_attribute pythia.dump
pg_restore -U postgres -d test -Fc --data-only --table corpus pythia.dump
pg_restore -U postgres -d test -Fc --data-only --table document_corpus pythia.dump
pg_restore -U postgres -d test -Fc --data-only --table lemma pythia.dump
pg_restore -U postgres -d test -Fc --data-only --table word pythia.dump
pg_restore -U postgres -d test -Fc --data-only --table span pythia.dump
pg_restore -U postgres -d test -Fc --data-only --table span_attribute pythia.dump
pg_restore -U postgres -d test -Fc --data-only --table word_count pythia.dump
pg_restore -U postgres -d test -Fc --data-only --table lemma_count pythia.dump

./pythia bulk-write c:/users/dfusi/desktop/ac/bulk -d test
```

## [5.1.4] - 2025-02-11

- 2025-02-11: fix to lemma SQL query builder for missing AND before pos in some circumstances.
- 2025-02-09: updated packages.

## [5.1.2] - 2025-02-08

- 2025-02-08: fix to `XmlHighlighter` for namespace handling.

## [5.1.1] - 2025-02-08

- 2025-02-08: fix to `InsertLemmaCountsAsync` (avoid null lemmata).

## [5.1.0]- 2025-02-06

- 2025-02-06:
  - added pos to lemma.
  - partially refactored lemma index building procedure.

## [5.0.7] - 2025-01-29

- 2025-01-29:
  - updated packages (affecting only API and MsSql).
  - fixes to `XmlHighlighter`.

## [5.0.6] - 2025-01-20

- 2025-01-20:
  - fix to elapsed time in CLI.
  - added optional notification to build word index command.
  - updated packages.
- 2025-01-14: updated packages and fix to messaging in index command.
- 2025-01-11:
  - updated test packages.
  - added notification to indexing command in CLI tool. Please notice that currently this uses [MailJet](https://www.mailjet.com) and it requires you to save your API keys into environment variables (named `MAILJET_API_KEY_PUBLIC` and `MAILJET_API_KEY_PRIVATE`).
- 2024-01-09: updated packages (not affecting packaged libraries).
- 2024-12-29: updated packages.
- 2024-12-19: updated packages.
- 2024-12-16: updated packages.

## [5.0.5] - 2024-12-05

- 2024-12-05: updated packages and generated Docker image 5.0.5.
- 2024-12-01: updated packages.
- 2024-11-22: moved Corpus projects into Pythia solution, as Pythia is now the primary (and currently only) client of Corpus.
- 2024-11-21: fix to `XmlStructureParser`: length of detected structure must exactly overlap the length of the source XML element to allow proper highlight.

## [5.0.3] - 2024-11-21

- 2024-11-21: updated Corpus packages (refactored XML text picker). ⚠️ This change implies that in your profile configuration for the XML text picker you should leave the default `HitOpen` and `HitClose` escapes as double braces, rather than setting them to opening and closing tags of an `hi` element, and set the new text picker's `HitElement` to the hit element used to wrap highlighted text, e.g. `<hi rend="hit"></hi>`. This is because the text picker will now use the `HitElement` to wrap the highlighted text, and will insert it in the document structure as required to preserve it. Also, you should set `WrapperPrefix` to some wrapper element's opening tag, like `<div>`, and `WrapperSuffix` to the corresponding closing tag, like `</div>`, to ensure that the highlighted text is always wrapped in a container element, even when the text spans across multiple nodes.
- 2024-11-19:
  - updated packages.
  - refactored API code to remove `Startup` class.
- 2024-11-17: replaced Swagger with Scalar (open `scalar/v1`) leveraging .NET 9 OpenAPI components:
  - remove package `Swashbuckle.AspNetCore`.
  - add packages `Microsoft.AspNetCore.OpenApi` and `Scalar.AspNetCore`.
  - remove `ConfigureSwaggerServices` method from `Startup`.
  - add `Scalar.AspNetCore` package, configuring its endpoints in `Startup.Configure` by calling `endpoints.MapOpenApi();` and `endpoints.MapScalarApiReference();`.

## [5.0.1] - 2024-11-16

- 2024-11-16:
  - removed obsolete code.
  - fixed missing check for `NOT` + left/right align in listener.
- 2024-11-15: fix to some span distance functions: `pyt_is_overlap_within`, `pyt_is_left_aligned`, `pyt_is_right_aligned` for corner cases.
- 2024-11-14: fix to dump map command.

## [5.0.0] - 2024-11-13

- 2024-11-13:
  - added POS filter to word index builder.
  - ⚠️ upgraded to .NET 9.

## [4.2.1] - 2024-11-10

- 2024-11-10: added new features to XML structure parser: options `OverriddenPos` and `RemovedPosTags` for ghost structure definitions allow to override the POS assigned to a token contained in a ghost structure, and to remove other POS-dependent tags assigned to it on the basis of a wrong POS assumption. This is useful for instance for TEI elements like `abbr`, `foreign`, or `date`, where the POS tagger might be fooled into assuming the wrong POS. For example, the `abbr` definition might be like this:

```json
{
  "Name": "abbr",
  "XPath": "//tei:abbr",
  "ValueTemplate": "1",
  "TokenTargetName": "abbr",
  "OverriddenPos": "ABBR",
  "RemovedPosTags": [ "clitic", "definite", "degree", "deprel", "gender",
      "lemma", "mood", "number", "numtype", "person", "poss", "prontype",
      "tense", "verbform"
  ]
},
```

> Of course `ABBR` is a custom POS tag. You might as well use a standard tag like `SYM`, but this would fail to give a specific status to abbreviations.

## [4.2.0] - 2024-11-10

- 2024-11-10:
  - refactored standard tokenizer to split on currency characters.
  - refactored Italian token and literal filters to preserve digits and currency characters. This means that using this tokenizer now a currency symbol or a number is a token and they are not discarded from the index.
  - rewritten XML sentence parser using `XmlTagRangeSet` for a more robust implementation and better text values.
  - refactored `XmlTagFillerTextFilter` using `XmlTagRangeSet` for a more robust implementation.
- 2024-11-08:
  - added the feature to create integer-only bins in words index.
  - updated packages.
- 2024-10-31:
  - added dump text spans command to the CLI, while implementing the corresponding methods in the repository. All versions bumped to 4.1.6.
  - fix to `XmlSentenceParser`: a new implementation for `FillEndMarkers` resolves an issue arising when dealing with explicit namespaces in XML documents. The new implementation uses a more robust approach not relying on `OuterXml()`, which produces an XML code which may not align with the input code because of an inserted `xmlns` attribute. So, in code `<TEI xmlns="http://www.tei-c.org/ns/1.0"><text><body><p>It is 5 <choice><abbr>P.M.</abbr><expan>post meridiem</expan></choice>.</p></body></text></TEI>` it should now correctly replace dots with spaces inside the `abbr` element thus getting `P M ` from `P.M.`.
  - added `YearDateValueCalculator`.
- 2024-10-30: updated packages.
- 2024-10-18:
  - added more stats.
  - updated packages.
- 2024-10-16: added missing span stats to SQL repository implementation.

## [4.1.1] - 2024-10-16

- 2024-10-16:
  - better metadata for controllers.
  - updated packages.
- 2024-10-10: updated packages.
- 2024-10-05:
  - updated packages to include improvements in the `Corpora` library. These improvements now allow specifying XPath expressions returning a single value rather than a nodeset as XML structure parser value template arguments.
  - set XML sentence parser result value to be the count of the (whitespace-normalized) characters in the sentence.
- 2024-10-02: updated packages (including Corpora upgraded to .NET 8).

## [4.1.0] - 2024-09-19

- 2024-09-19: **rewritten listeners** to allow for fully recursive queries freely mixing logical and location operators. This is not a breaking change, as the grammar stays the same; I just changed its translation to SQL. The old listener is still here, though deprecated, and the SQL builder can call it via `LegacyBuild`.

Essentially the query DSL is based on single name-operator-value expressions, named pairs because they couple a name and a value, and connects these pairs into expressions using two types of operators:

- logical operators (`AND`, `OR`, `AND NOT`);
- special operators, called location operators, which are rendered in SQL in 2 possible ways:
  - as an `INNER JOIN` between left and right pairs;
  - as a `WHERE NOT EXISTS(SELECT 1 FROM ... WHERE ...)` when negated, where the subquery involves the left and right pairs.

The query DSL also allows for brackets for precedence.

So in general I am following this conversion approach:

- each pair, which is a terminal, is converted to a CTE. I build a list of these CTEs, like `WITH s1 AS SELECT..., s2 AS SELECT...` etc.
- for expressions involving no operators or logical operators, there is a 1:1 correspondance between the DSL and SQL: brackets are converted as brackets, and logical operators (`AND`, `OR`, `AND NOT`) are converted into set operators (`INTERSECT`, `UNION`, `EXCEPT`).

So for instance, from a query like "(a OR b) AND c", assuming that a=s1, b=s2, and c=s3, I would get something like:

```sql
(
SELECT * FROM s1
UNION
SELECT * FROM s2
)
INTERSECT
SELECT * FROM s3
```

Location operators instead (LOCOP) require a different syntax. For instance, "a LOCOP b" is converted to:

```sql
SELECT * FROM s1
INNER JOIN s2 ON ...s1 and s2 conditions...
```

and "a NOT LOCOP b" is converted to:

```sql
SELECT * FROM s1
WHERE NOT EXISTS(SELECT 1 FROM s2 WHERE ...s1 and s2 conditions...)
```

The problem arises when dealing with groups (as defined by brackets) having at any of both of their sides a LOCOP. So, "(a OR b) AND c"; "a AND (b OR c)"; "(a OR b) AND (c OR d)" pose no issues for the conversion, because I can just output brackets and operators where they are in the original DSL. Instead, for LOCOP I have a different syntax. Also, a LOCOP is implemented using a custom PostgreSQL function, which must be called with the names of the left and right side terms it should evaluate for their location. For instance, A simple query like "a LOCOP b" would produce a SQL code like this:

```sql
-- CTE list
WITH s1 AS ..., s2 AS ...
-- result: this is the query built by the listener
, r AS
(
-- pyt_is_near_within(a.p1, a.p2, b.p1, b.p2, n=0, m=0)
SELECT s1.* FROM s1
INNER JOIN s2 ON s1.document_id=s2.document_id AND
pyt_is_near_within(s1.p1, s1.p2, s2.p1, s2.p2, 0, 0)
) -- r
-- ... omitted final code which selects from r
```

Here I just have two simple terms, a and b; but if I have "a LOCOP (b OR c)", or "(a OR b) LOCOP c", or "(a OR b) LOCOP (c OR d)", this requires wrapping the CTE subqueries into a subquery with an alias, so that I can use that alias to refer to the group from the function. So, I wrote two new listeners which (a) collect all the pairs, numbering them progressively (s1, s2, ...) and generating their CTE SQL; and (b) generate the query by putting the various CTEs together with the correct operators, brackets, and nesting, using a stack of SQL fragments. So, now the conversion happens in two steps, and the two listeners are used in sequence. The old listener is still here and it is still the default, but it will be deprecated and replaced as soon as I am sure that the new listeners are working correctly. Currently, a new set of tests is used for the SQL query builder, and the build-sql command in the CLI tool can be used to test the new listeners when passing `-n`.

- 2024-09-18:
  - changed XML structure parser so that the structure value is saved in `span` rather than being added as a `value` attribute.
  - added `_` prefix for structure attributes. This allows queries to refer to multiple structure attributes rather than just to the structure's name. For instance, `[$fp-lat] AND [_value="pro tempore"]` means that not only we want to find a structure named `fp-lat`, but also that the value of this structure should be `pro tempore`. Should we use `value` we would find nothing, because any non `_`-prefixed name implies a token's attribute.
  - added indexing option for words index: `-n` allows specifying which tokens should be excluded from the index, by providing the name of any attributes which should NOT be attached to that token. For instance, adding `-n email -n foreign -n pers-name` would exclude from words index (and consequently from lemmata index) all the tokens having at least 1 attribute named `email`, `foreign`, or `pers-name`. This allows pulluting the word and lemmata index with irrelevant data.
- 2024-09-16: updated packages.
- 2024-09-09: updated packages.

## [4.0.3] - 2024-08-31

- 2024-08-29:
  - fixed right align implementation.
  - updated documentation.
  - updated packages.

## [4.0.2] - 2024-08-10

- 2024-08-10: refactored locop translation.
- 2024-08-09:
  - added search export endpoint.
  - refactored search endpoint as GET.
- 2024-08-05: made `ITokenFilter` async.
- 2024-07-31: ⚠️ model refactoring in progress, bumping all the versions to 4.x.x (release 3.0.3 is the last with the old model): a more denormalized storage model replaces the original one to enhance performance and simplify code:
  - the SQL schema has been updated to reflect the new model.
  - the index repository has been updated to reflect the new model.
  - CLI tool and API have been updated to reflect the new model.
  - terms have been replaced by words and lemmata.
  - more tests are being added.
  - some documentation has been updated, but more is needed.
- 2024-07-15: updated packages.

## [3.0.5] - 2024-06-03]

- 2024-06-03: updated packages.

## [0.0.12] - 2024-05-27

- 2024-05-27: updated test packages.
- 2024-05-22: updated packages.
- 2024-05-15: updated packages and refactored authentication according to the updated auth library. Application-specific models and user mappers now are no longer required.
- 2024-05-08: updated packages.
- 2023-11-27: ⚠️ upgraded to .NET 8.
- 2023-10-02: updated packages.
- 2023-09-26: updated packages.
- 2023-06-29: added `check-meta` command to CLI.
- 2023-06-28: updated packages.
- 2023-04-13:
  - fixes in default query in CLI tool build-sql command.
  - added `id` privileged attribute to document search. You can now do queries including document ID filters, like `[@id="1"];[value="hello"]`. This is especially useful when testing, to restrict results to a single document. You can use any valid numeric operator, or even use the string-equals operator, which internally gets remapped to numeric-equals.

## [0.0.11] - 2023-04-11

- 2023-04-07: rebuilt ANTLR artifacts after adding the missing `AND` to `txtExpr` in the grammar.
- 2023-04-05:
  - added Chiron experimental plugins.
  - fixed sort by reversed value in terms query builder.

## [0.0.10] - 2023-03-29

- 2023-03-29: more commands.
- 2023-03-27:
  - updated packages.
  - more indexes in PgSql scheme.

## [0.0.9] - 2023-03-25

- 2023-03-25: fix to terms distribution "other" count.
- 2023-03-24: updated packages.
- 2023-03-09: fix to `XmlTagFillerTextFilter`: when extracting XML elements to be filled, and getting their outer XML, the default namespace is added even though not present in the source XML code. This caused the outer XML length to be larger than the original one, and thus the filling process would proceed beyond its right boundary, overwriting other text. As specified in the [docs](https://learn.microsoft.com/en-us/dotnet/standard/data/xml/managing-namespaces-in-an-xml-document), "while usually a `xmlns` attribute is followed by `:` and a prefix like `xmlns:tei`, to define a default namespace you use the bare `xmlns` name without colon and prefix" (this is an unprefixed namespace, not a null namespace; a null namespace cannot exist); "the default namespace is declared in the root element and applies to all unqualified elements in the document. Default namespaces apply to elements only, not to attributes. To use the default namespace, omit the prefix and the colon from the declaration on the element". For a more robust solution, the filler compares the outer XML of its target elements with the source XML code without taking into account mismatches due only to an `xmlns` attribute present in one of the two compared strings (if both strings have `xmlns`, they must be equal -- otherwise an exception will be thrown).

## [0.0.8] - 2023-02-27

- 2023-02-25: updated packages.
- 2023-02-12: updated packages.

## [0.0.7] - 2023-02-12

- 2023-02-06: updated packages.
- 2023-01-31:
  - refactored infrastructure to use new `Fusi.Tools.Configuration` rather than `Fusi.Tools.Config`. This also implied upgrading `Corpus` dependencies to 8.x.x. As a consequence, `SimpleInjector` dependency was dropped. Factories at `Pythia.Api.Services` were updated so that now they build their own `IHost` instance configured according to the specified profile. The same happened to all the `Pythia.Cli.Plugin...` providers.
  - updated references to the new `Fusi.Microsoft.Extensions.Configuration.InMemoryJson`, which no more depends on Newtonsoft JSON libraries and added `IHostBuilder`-related extensions.
  - all the library versions have bumped from `2.1.0` to `3.0.0`.

## [0.0.6] - 2023-01-30

- 2023-01-26: added bulk export command and `-i` option to add profiles command.
- 2023-01-17: updated packages.
- 2023-01-13: refactored CLI to use [Spectre Console](https://spectreconsole.net).

## [0.0.5] - 2023-01-12

- 2023-01-12: updated packages.
- 2023-01-09: refactored CLI infrastructure.
- 2022-12-26:
  - refactored terms query builder to use additional table `token_occurrence_count` which is populated by the new repository's method `FinalizeIndex`.
  - added value length min/max filters to term filters.
- 2022-12-22: added terms distribution.
- 2022-12-17: added `Id` to `SearchResult` for better handling of search results by client code.

## [0.0.4] - 2022-12-15

- 2022-12-15: updated packages.
- 2022-12-08:
  - added context to filters.
  - added UDP project.
- 2022-11-10: upgraded to NET 7.
- 2022-11-05:
  - refactored all projects for nullability check.
  - all versions aligned to 2.1.0.
- 2022-10-27: updated packages.
- 2022-09-02: updated packages with fix in Corpus document sort.
- 2022-08-27: updated packages.
- 2022-06-28: updated packages.
- 2022-05-17: updated packages and fixed test DD SQL.
- 2022-04-18: updated packages and regenerated ANTLR artifacts with new version.

## [0.0.1] - 2022-01-17

- Upgraded all libraries to .NET 6.0.
