# Vispl.HRManagement.PortalHost

Runs the existing HR portal UI (`Vispl.HRManagement.UI`) on the approved SQL script's schema only. It never creates
or alters tables, and refuses to start if any table or column differs from the script. Screens whose storage has not
been written for this schema yet report that they are not connected.

Connected so far: sign-in, sign-out and change password (`dbo.Users`, `dbo.Roles`). `Admin` and `HR_Manager` can sign in.

## First-time setup

Create the database as described in `../Vispl.HRManagement.PortalApi/README.md`. **Never rerun that script on a
database with data in it: it drops every table.** Then set a password (you are prompted for it):

```powershell
dotnet run -- set-password hr.manager@abc.com
```

Run with `dotnet run` and open http://localhost:7030.
