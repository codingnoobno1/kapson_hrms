# Vispl.HRManagement.PortalHost

Runs the existing HR portal UI (`Vispl.HRManagement.UI`) on the approved SQL script's schema only. It never creates
or alters tables, and refuses to start if any table or column differs from the script. Screens whose storage has not
been written for this schema yet report that they are not connected.

Connected so far: sign-in, sign-out and change password (`dbo.Users`, `dbo.Roles`), and every master screen except Link
Allowances / Deductions With Grade. The employee explorer,
hierarchy, all eight employee tabs and the employee pickers are connected too, except salary amounts. `Admin` and `HR_Manager` can sign in.

Values the schema cannot hold are refused with a message, never dropped: Sub Category on document categories, Leave Allowed
(Per Month) other than 0 on grades, Break 2 and Break Grace Time on shifts, notes on shift assignments, holidays for one
location, the holiday type Restricted, the rounding mode No Rounding, and display order for lists without a DisplayOrder column.

Aadhaar and bank account numbers are stored as plain digits because the schema's length and digit rules reject encrypted
values; screens only receive the last four digits. Uploads are kept in `.data/media` (`MediaStorage:RootPath`), which must be
backed up together with the database.

## First-time setup

Create the database as described in `../Vispl.HRManagement.PortalApi/README.md`. **Never rerun that script on a
database with data in it: it drops every table.** Then set a password (you are prompted for it):

```powershell
dotnet run -- set-password hr.manager@abc.com
```

Run with `dotnet run` and open http://localhost:7030.
