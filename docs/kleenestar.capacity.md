![KleeneStar](https://raw.githubusercontent.com/kleenestar-project/.github/main/docs/assets/img/banner.png)

# Capacity Report

Which machine **KleeneStar** needs, and how many people can work on it at the same time. The figures were measured with the load test of this repository (`src/KleeneStar.LoadTest`) on 2026-12-30, on SQLite, the only database there is.

## Recommendation

A *simultaneous user* is somebody who is working in the interface at this moment and opens or changes something every 15 seconds on average, not everybody who has an account or an open browser window.

|Objects      |Processors|Memory|Simultaneous users|With the garbage collector for servers
|-------------|---------:|-----:|-----------------:|--------------------------------------:
|up to 50,000 |2         |2 GB  |15                |not measured
|up to 10,000 |4         |4 GB  |35                |50
|up to 50,000 |4         |4 GB  |**25**            |35

**4 processors and 4 GB of memory for up to 25 simultaneous users** is the recommendation for an installation that grows. If one in ten accounts is working at the same time - an assumption, not a measurement - that is a team of about 250 people.

- **More processors do not help.** 35 users on 50,000 objects missed the goal on 6 processors as on 4. Beyond the figures above **KleeneStar** is not recommended today.
- **Raise the connection limit above 40 users.** The shipped `webexpress.settings.json` admits 300 connections (`WebExpress:Kestrel:MaxConcurrentConnections`). A browser takes up to seven of them over HTTP/1.1: six for requests and one for the live updates. With 50 users the limit was reached and connections were refused, although half of the processor time was free. With `2000` no request failed.
- **Memory:** within the recommendation the process needed 0.6 to 1.3 GB at most; with 25 users it also stayed within the goal when its managed memory was limited to 1 GB. The recommendation adds the operating system and the file cache, from which SQLite reads. An overloaded host took up to 3 GB.
- **Set the garbage collector for servers** (environment variable `DOTNET_gcServer=1`) on 4 processors. It is not the default of the host, and each of its steps was measured once only.
- **Disk:** about 26 MB per 1,000 objects with their history and comments, attachments not included, plus the backups (14 copies by default). Use a local disk: SQLite needs working file locks, which network file systems often lack.
- **One instance only.** The database is a file; a second instance on the same file damages it ([architecture](kleenestar.architecture.md)).

## Criteria

A step counts as passed when, over the whole measurement,

- half of the pages are complete within 1 second and 95 % within 3 seconds, header menus and the data of the controls included,
- 95 % of the changes are stored and shown within 3 seconds, and
- no request fails and no write gives up on the locked database.

## Results

Page and change times are the time until half (p50) or 95 % (p95) of them were complete. *Processor* is the share of the processors given to the host, *memory* the peak of the process.

### 50,000 objects (database 1.3 GB)

|Processors|Users|Connection limit|Page p50|Page p95|Change p95|Processor|Memory|Failed|Passed|Remark
|---------:|----:|---------------:|-------:|-------:|---------:|--------:|-----:|-----:|------|------------------
|2|10|2000|0.6 s|2.4 s|1.7 s|26 %|0.6 GB|0|yes|
|2|15|2000|0.7 s|2.7 s|2.1 s|38 %|0.7 GB|0|yes|
|2|25|300|1.0 s|4.4 s|2.1 s|59 %|0.8 GB|0|no|
|2|50|300|10.5 s|20.6 s|15.9 s|96 %|1.1 GB|71|no|
|4|10|2000|0.6 s|1.8 s|1.5 s|14 %|0.6 GB|0|yes|
|4|15|2000|0.6 s|2.4 s|2.3 s|21 %|1.1 GB|0|yes|
|4|25|2000|0.7 s|2.4 s|1.6 s|31 %|0.8 GB|0|yes|
|4|25|300|0.9 s|3.3 s|2.5 s|35 %|1.1 GB|0|no|
|4|35|2000|1.5 s|5.6 s|5.5 s|55 %|1.2 GB|0|no|
|4|50|2000|5.2 s|11.0 s|11.4 s|82 %|2.4 GB|0|no|
|4|50|2000|3.7 s|15.5 s|11.9 s|84 %|2.1 GB|0|no|
|4|50|300|2.6 s|13.9 s|6.2 s|78 %|1.1 GB|126|no|
|4|25|2000|0.7 s|2.4 s|1.5 s|32 %|0.8 GB|0|yes|heap limited to 1 GB
|4|25|2000|0.6 s|2.1 s|1.5 s|30 %|1.1 GB|0|yes|server GC
|4|35|2000|0.7 s|2.6 s|2.8 s|52 %|1.3 GB|0|yes|server GC
|4|50|2000|2.2 s|6.6 s|5.0 s|86 %|1.9 GB|0|no|server GC
|6|25|300|0.8 s|2.6 s|2.3 s|26 %|0.9 GB|0|yes|
|6|35|2000|1.2 s|4.8 s|3.2 s|44 %|1.6 GB|0|no|
|6|50|2000|6.2 s|13.3 s|10.5 s|79 %|3.0 GB|0|no|
|6|50|300|2.8 s|12.3 s|5.2 s|69 %|1.7 GB|118|no|

### 10,000 objects (database 267 MB)

|Processors|Users|Connection limit|Page p50|Page p95|Change p95|Processor|Memory|Failed|Passed|Remark
|---------:|----:|---------------:|-------:|-------:|---------:|--------:|-----:|-----:|------|------------------
|2|25|300|0.5 s|3.2 s|1.4 s|39 %|0.6 GB|0|no|
|2|50|2000|5.0 s|13.5 s|12.8 s|91 %|1.1 GB|0|no|
|2|50|300|1.0 s|11.8 s|8.2 s|76 %|0.8 GB|157|no|
|2|100|300|16.0 s|33.8 s|11.9 s|93 %|1.0 GB|92|no|
|4|25|300|0.4 s|1.6 s|2.4 s|22 %|0.7 GB|0|yes|
|4|35|2000|0.4 s|1.5 s|3.0 s|34 %|0.8 GB|0|yes|
|4|50|2000|0.6 s|4.5 s|5.4 s|56 %|1.2 GB|0|no|
|4|50|300|0.6 s|1.8 s|1.8 s|47 %|0.8 GB|148|no|
|4|75|2000|5.5 s|14.3 s|11.9 s|78 %|1.2 GB|0|no|
|4|100|300|3.0 s|17.0 s|4.9 s|84 %|0.9 GB|659|no|
|4|35|2000|0.3 s|1.3 s|1.4 s|32 %|0.8 GB|0|yes|server GC
|4|50|2000|0.5 s|1.9 s|1.9 s|53 %|0.9 GB|0|yes|server GC

*Failed* counts refused or broken connections, all of them in the steps with the connection limit of 300. Every step was measured once; rows that look alike are separate runs. A host whose connections are refused has less to do, because the live updates of these users stop; this is the likely reason why some steps with the limit of 300 look faster than those with 2000. *Server GC* marks the steps with the garbage collector for servers.

The host was ready 5 seconds after its start with 10,000 objects and after 8 to 9 seconds with 50,000.

### Write conflicts in SQLite

SQLite admits one writer at a time; every other write waits for it. Two things were measured: how often the write lock was taken during normal work, and what happens when 25 users write at the very same moment.

- **During normal work the lock is no bottleneck.** With 50,000 objects it was taken in 0.2 to 2.9 % of the attempts of a probe, for 111 ms at the longest. With 100 users on 10,000 objects it was 9.9 % and 365 ms.
- **No write gave up on the locked database**, in no step and in no burst. A write waits instead of failing.
- **Comments and edits:** all of the 25 simultaneous writes were stored, with 95 % of them done after 1.2 to 2.7 seconds.
- **Creating objects:** when 25 users create an issue in the same workspace at the same moment, every object is stored under a key of its own. In 100 simultaneous creations with 2 and 100 with 4 processors (10,000 objects) none was refused; 95 % of them were done after 5.0 and 3.5 seconds.

## Where the Time Goes

- **Loading all objects of a workspace.** The board of a workspace reads all of its issues, up to 7,800 in the generated data, and is the slowest page: 3 to 4 seconds with 25 users.
- **Header menus.** Every page loads nine lists for the header, 40 to 50 ms each.
- **Garbage collection.** The host uses the collector for workstations. With the one for servers, 95 % of the pages of 35 users on 50,000 objects were complete after 2.6 instead of 5.6 seconds, for 0.1 to 0.2 GB more memory.
- **Not the write lock of SQLite.** It was hardly ever taken (see above), and exchanging the garbage collector alone, with the same database and the same queries, halved the time. SQLite works inside the process of the host, so the processor time of its queries is part of the figures; how large that part is was not measured. A database server is needed for several instances; that it would make a page faster is not to be expected without the changes named here.
- **Fixed on the way.** Looking up an object by its key read every object of the installation, dozens of times per page. The exact key is now asked for first, which the index answers. A page of an issue took one user 1,843 ms before and 637 ms after; with 25 users on 4 processors the median page took 4.4 seconds before and less than 1 second after.
- **Fixed afterwards.** The next key of a workspace was computed from the existing ones without a lock, so 38 to 80 % of 25 simultaneous creations were given a key twice and refused with `400`. A key is now reserved in the database before it is used (`ModelHub.ReserveObjectKey`).

## Method

**Data.** The demo data of the project is copied, with values, history, comments and labels, until the wanted number of objects is reached. The database for 50,000 objects holds 44,953 issues, 3,152 documents, 1,120 assets and 775 blog posts in 11 workspaces, the largest with 7,829 objects, with 1.4 million field values, 149,000 comments, 171,000 commits and 527 accounts. Attachments and relations are not multiplied.

**Users.** Every simulated user has an account and a session of their own, is no administrator, and loads what a browser loads: the page, the nine lists of the header, the data of the controls, over six connections, and keeps the connection for live updates open. When an object changes, open pages reload what shows it. Files that browsers cache (scripts, styles, pictures) are left out. The users read a page for 15 seconds on average and then

|Step                          |Share
|------------------------------|-----:
|open the issue table          |30 %
|open an issue                 |30 %
|open a board                  |8 %
|search                        |8 %
|open a document               |8 %
|open the start page           |4 %
|comment on an issue           |4 %
|edit an issue                 |3 %
|move an issue to another state|3 %
|create an issue               |2 %

**Measurement.** The host is the `Release` build, a process of its own, confined to the given number of processors; the simulated users run on the others. Each step lasts 60 seconds after 20 seconds of warm-up (90 seconds with 10 and 15 users).

**Machine.** Virtual machine with 8 logical processors (Intel Core Ultra 9 285H), 24 GB of memory, virtual disk, Windows 11 Pro, .NET 11.0.1.

**Limits of the figures.**

- 25 users open about 80 pages per minute, so the 95 % figure rests on few pages. Between runs of the same step it differed by up to 40 %.
- Host and users shared one machine, without a network between them. Linux, containers and slower disks were not measured. A processor of a rented server is often slower than one of this machine: plan a reserve.
- Imports, exports, large automations and backups did not run beside the users.
- Memory was observed over minutes, not days.

## Repeating the Measurement

Run the test on a machine that does nothing else. It needs 5 GB of disk space for its database and copies, and generates the database on the first run.

```
cd KleeneStar/src
dotnet build KleeneStar.LoadTest/KleeneStar.LoadTest.csproj --configuration Release
dotnet KleeneStar.LoadTest/bin/Release/net11.0/KleeneStar.LoadTest.dll
```

On Windows a `Release` build of the host also packs it, which the environment variable `DOTNET_RUNNING_IN_CONTAINER=true` skips.

|Option          |Meaning                                                        |Default
|----------------|---------------------------------------------------------------|--------------------
|`--objects`     |Objects in the database                                        |`50000`
|`--accounts`    |Accounts beside those of the demo data                         |`500`
|`--users`       |Simultaneous users, one step each                              |`25,50,100,150,200`
|`--cores`       |Processors of the host, one series each                        |`2,4,6`
|`--seconds`     |Length of a step                                               |`60`
|`--warmup`      |Warm-up before each series                                     |`20`
|`--think`       |Mean seconds between two steps of a user                       |`15`
|`--connections` |Connection limit of the host                                   |the shipped setting
|`--heap`        |Limit of the managed memory of the host in MB                  |none
|`--seed`        |Seed of all random choices                                     |`4711`
|`--data`        |Folder of the generated database                               |temporary folder
|`--out`         |Folder of the report (`load.md`, `load.json`)                  |`load-report`

The same options lead to the same data and the same choices of the users. A series ends early once the host is saturated. A run without options repeats the steps with 50,000 objects and the connection limit of 300; the others were started with `--connections 2000`, `--objects 10000`, or the environment variable `DOTNET_gcServer=1`, which the host inherits.
