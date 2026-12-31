# Vispl.HRManagement.PortalApi

Backend for `Vispl.HRManagement.Portal`. It uses only the schema in
`Database/HrManagemtDb_CreateNew29062026NEW.sql`, never creates or alters tables, and refuses to start if any
table or column in the database differs from that script.

## First-time setup

**The script drops and recreates every table. Run it only on a new database, never on one holding data you need.**

```powershell
sqlcmd -S "localhost\SQLEXPRESS" -E -C -I -f 65001 -i Database\HrManagemtDb_CreateNew29062026NEW.sql
```

The script's sample accounts have no usable password. Set one (you are prompted for it):

```powershell
dotnet run -- set-password hr.manager
```

Only the `Admin` and `HR_Manager` roles can sign in.

## Run

`dotnet run` here (http://localhost:7020), then `dotnet run` in `Vispl.HRManagement.Portal` (http://localhost:7010).

If the approved script changes, replace it and regenerate `Database/schema-manifest.txt` with the query in `SchemaGuard.cs`.
