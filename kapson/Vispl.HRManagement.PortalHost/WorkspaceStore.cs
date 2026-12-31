using System.Globalization;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Vispl.HRManagement.Contracts.Admin;
using Vispl.HRManagement.DL.ITF.Admin;
using Vispl.HRManagement.PortalApi;

namespace Vispl.HRManagement.PortalHost;

/// <summary>
/// The employee form on the script's employee tables. A submitted employee is spread over those tables; a draft is an
/// inactive dbo.Employee row plus the whole form as JSON in dbo.OnboardingWizardDraft, which exists for that purpose.
/// </summary>
public sealed class WorkspaceStore(Db db, FileStore files) : IEmployeeWorkspaceRepository
{
    private const int MaxDocumentKb = 5120; // CK_Doc_FileSize

    public async Task<IReadOnlyList<EmployeeExplorerItemRecord>> ListExplorerAsync(string tenantKey, CancellationToken cancellationToken = default) =>
        (await db.QueryAsync("""
            SELECT e.EmployeeNo, e.EmployeeCode, e.FirstName, e.LastName, e.ProfilePhoto, s.DesignationName, d.DepartmentShortName,
                   CASE WHEN b.SubDepartmentCode IS NULL THEN NULL ELSE CONCAT(p.DepartmentShortName, '_', b.SubDepartmentCode) END AS SubDepartment,
                   v.DivisionShortName, v.OfficeLocation, r.GradeShortName, e.DateOfJoining, e.OfficialEmail, e.OfficialMobile, e.ReportingManagerNo,
                   e.EmployeeStatus, RTRIM(g.GenderCode) AS Gender, e.FatherHusbandName, CAST(CASE WHEN w.IsSubmitted = 0 THEN 1 ELSE 0 END AS bit) AS IsDraft
            FROM dbo.Employee e
            JOIN dbo.Department d ON d.DepartmentNo = e.DepartmentNo
            JOIN dbo.Designation s ON s.DesignationNo = e.DesignationNo
            JOIN dbo.Gender g ON g.GenderNo = e.GenderNo
            LEFT JOIN dbo.SubDepartment b ON b.SubDepartmentNo = e.SubDepartmentNo
            LEFT JOIN dbo.Department p ON p.DepartmentNo = b.DepartmentNo
            LEFT JOIN dbo.Division v ON v.DivisionNo = e.DivisionNo
            LEFT JOIN dbo.Grade r ON r.GradeNo = e.GradeNo
            LEFT JOIN dbo.OnboardingWizardDraft w ON w.EmployeeNo = e.EmployeeNo
            ORDER BY e.EmployeeCode
            """)).Select(row => new EmployeeExplorerItemRecord(
                (int)row["EmployeeNo"]!, (string)row["EmployeeCode"]!, (string)row["FirstName"]!, null, (string)row["LastName"]!, null,
                row["ProfilePhoto"] as string, (string)row["DesignationName"]!, (string)row["DepartmentShortName"]!, row["SubDepartment"] as string,
                row["DivisionShortName"] as string, row["OfficeLocation"] as string ?? "", GradeCode(row["GradeShortName"]), Date(row["DateOfJoining"])!.Value,
                row["OfficialEmail"] as string, row["OfficialMobile"] as string, row["ReportingManagerNo"] as int?, (string)row["EmployeeStatus"]!,
                (string)row["EmployeeStatus"]! != "Inactive", (bool)row["IsDraft"]!, row["Gender"] as string, row["FatherHusbandName"] as string)).ToList();

    public async Task<IReadOnlyList<string>> GetAllEmployeeNumbersAsync(string tenantKey, CancellationToken cancellationToken = default) =>
        (await db.QueryAsync("SELECT EmployeeCode FROM dbo.Employee")).Select(row => (string)row["EmployeeCode"]!).ToList();

    public async Task<string?> FindConflictAsync(string tenantKey, long? excludeEmployeeId, string employeeNumber, string? email,
        string? normalizedPhone, string? panNumber, CancellationToken cancellationToken = default)
    {
        var match = (await db.QueryAsync("""
            SELECT TOP 1 CONCAT(FirstName, ' ', LastName, ' (', EmployeeCode, ')') AS Who,
                   CASE WHEN EmployeeCode = @code THEN 'Employee code' WHEN OfficialEmail = @email THEN 'Email'
                        WHEN OfficialMobile = @phone THEN 'Mobile number' ELSE 'PAN' END AS What
            FROM dbo.Employee
            WHERE EmployeeNo <> @id AND (EmployeeCode = @code OR OfficialEmail = @email OR OfficialMobile = @phone OR PANNumber = @pan)
            """, ("@id", excludeEmployeeId ?? 0), ("@code", employeeNumber), ("@email", email), ("@phone", normalizedPhone), ("@pan", panNumber))).SingleOrDefault();
        return match is null ? null : $"{match["What"]} already belongs to {match["Who"]}.";
    }

    public async Task<EmployeeWorkspaceAggregate?> GetAsync(string tenantKey, long employeeId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.OpenAsync();
        if (await DraftAsync(connection, null, employeeId) is { } draft)
        {
            draft.EmployeeId = employeeId;
            draft.AadhaarProtected = draft.BankAccountNumberProtected = null; // Never sent to the screen.
            return draft;
        }

        (string, object?)[] id = [("@id", employeeId)];
        var e = (await Db.QueryAsync(connection, null, """
            SELECT e.*, RTRIM(g.GenderCode) AS Gender, bg.BloodGroup AS Blood, RTRIM(m.StatusCode) AS Marital, RTRIM(rl.ReligionCode) AS Religion,
                   RTRIM(n.Code) AS Nationality, RTRIM(fo.OccupationShortName) AS FatherOcc, RTRIM(mo.OccupationShortName) AS MotherOcc,
                   d.DepartmentShortName, s.Code AS DesignationCode, s.DesignationName, v.DivisionShortName, r.GradeShortName,
                   CASE WHEN b.SubDepartmentCode IS NULL THEN NULL ELSE CONCAT(d.DepartmentShortName, '_', b.SubDepartmentCode) END AS SubDepartment
            FROM dbo.Employee e
            JOIN dbo.Gender g ON g.GenderNo = e.GenderNo
            JOIN dbo.BloodGroup bg ON bg.BloodGroupNo = e.BloodGroupNo
            JOIN dbo.MaritalStatus m ON m.MaritalStatusNo = e.MaritalStatusNo
            JOIN dbo.Nationality n ON n.NationalityNo = e.NationalityNo
            JOIN dbo.Department d ON d.DepartmentNo = e.DepartmentNo
            JOIN dbo.Designation s ON s.DesignationNo = e.DesignationNo
            LEFT JOIN dbo.Religion rl ON rl.ReligionNo = e.ReligionNo
            LEFT JOIN dbo.Occupation fo ON fo.OccupationNo = e.FatherOccupationNo
            LEFT JOIN dbo.Occupation mo ON mo.OccupationNo = e.MotherOccupationNo
            LEFT JOIN dbo.SubDepartment b ON b.SubDepartmentNo = e.SubDepartmentNo
            LEFT JOIN dbo.Division v ON v.DivisionNo = e.DivisionNo
            LEFT JOIN dbo.Grade r ON r.GradeNo = e.GradeNo
            WHERE e.EmployeeNo = @id
            """, id)).SingleOrDefault();
        if (e is null)
        {
            return null;
        }

        var addresses = (await Db.QueryAsync(connection, null, """
            SELECT a.AddressType, a.AddressLine1, a.AddressLine2, a.Pincode, RTRIM(c.CityCode) AS City, s.StateCodeSystem AS State, o.CountryCode AS Country
            FROM dbo.EmployeeAddress a
            LEFT JOIN dbo.City c ON c.CityNo = a.CityNo LEFT JOIN dbo.State s ON s.StateNo = a.StateNo LEFT JOIN dbo.Country o ON o.CountryNo = a.CountryNo
            WHERE a.EmployeeNo = @id
            """, id)).ToDictionary(row => (string)row["AddressType"]!, row => new EmployeeAddressItemDto
            {
                AddressType = (string)row["AddressType"]! == "Local" ? "Current" : "Permanent", Line1 = (string)row["AddressLine1"]!,
                Line2 = row["AddressLine2"] as string, CityCode = row["City"] as string, StateCode = row["State"] as string,
                CountryCode = row["Country"] as string, Pincode = row["Pincode"] as string
            });
        var permanent = addresses.GetValueOrDefault("Permanent") ?? new() { AddressType = "Permanent" };
        var current = addresses.GetValueOrDefault("Local") ?? new() { AddressType = "Current" };
        var fullName = $"{e["FirstName"]} {e["LastName"]}";
        var status = (string)e["EmployeeStatus"]!;

        var result = new EmployeeWorkspaceAggregate
        {
            EmployeeId = employeeId, TenantKey = tenantKey, IsActive = status != "Inactive", EmploymentStatusCode = status,
            Personal = new EmployeePersonalWorkspaceDto
            {
                EmployeeNumber = (string)e["EmployeeCode"]!, FirstName = (string)e["FirstName"]!, LastName = (string)e["LastName"]!,
                Email = e["OfficialEmail"] as string ?? "", Mobile = LocalMobile(e["OfficialMobile"] as string), AvatarUrl = e["ProfilePhoto"] as string,
                DateOfBirth = Date(e["DateOfBirth"]), JoinedOn = Date(e["DateOfJoining"])!.Value, GenderCode = e["Gender"] as string,
                DepartmentCode = (string)e["DepartmentShortName"]!, SubDepartmentCode = e["SubDepartment"] as string,
                DesignationCode = (string)e["DesignationCode"]!, JobTitle = (string)e["DesignationName"]!, DivisionCode = e["DivisionShortName"] as string,
                ReportingManagerId = e["ReportingManagerNo"]?.ToString(), MaritalStatusCode = e["Marital"] as string,
                BloodGroupCode = MasterStore.BloodGroupCode((string)e["Blood"]!), ReligionCode = e["Religion"] as string, NationalityCode = e["Nationality"] as string,
                FatherName = (string)e["FatherHusbandName"]!, FatherOccupationCode = e["FatherOcc"] as string,
                MotherName = (string)e["MotherName"]!, MotherOccupationCode = e["MotherOcc"] as string,
                PanNumber = (string)e["PANNumber"]!, AadhaarLast4 = ((string)e["AadhaarEIDNumber"]!)[^4..], VoterId = e["VoterID"] as string,
                PermanentAddress = permanent, CurrentAddress = current,
                SameAsPermanentAddress = addresses.Count == 2 && SameAddress(permanent, current)
            },
            Salary = new EmployeeSalaryWorkspaceDto { GradeCode = GradeCode(e["GradeShortName"]), ExcludeFromPayroll = (bool)e["ExcludeFromPayroll"]! }
        };

        result.Education = (await Db.QueryAsync(connection, null, """
            SELECT x.*, q.Code AS Qualification, RTRIM(l.Code) AS Level FROM dbo.EmployeeEducation x
            LEFT JOIN dbo.Qualification q ON q.QualificationNo = x.QualificationNo LEFT JOIN dbo.EducationLevel l ON l.EducationLevelNo = x.EducationLevelNo
            WHERE x.EmployeeNo = @id ORDER BY x.EduNo
            """, id)).Select(row => new EmployeeEducationItemDto
            {
                Id = (int)row["EduNo"]!, QualificationCode = row["Qualification"] as string, EducationLevelCode = row["Level"] as string,
                Institute = (string)row["InstituteName"]!, BoardOrUniversity = row["BoardUniversity"] as string, PassingYear = (short)row["PassingYear"]!,
                Percentage = row["Percentage"] as decimal?, Specialisation = row["SpecialisationField"] as string, IsHighest = (bool)row["IsHighestQual"]!
            }).ToList();

        result.PreviousCompanies = (await Db.QueryAsync(connection, null, """
            SELECT x.*, l.Code AS Reason FROM dbo.EmployeePreviousCompany x LEFT JOIN dbo.LeavingReason l ON l.LeavingReasonNo = x.LeavingReasonNo
            WHERE x.EmployeeNo = @id ORDER BY x.PrevCompNo
            """, id)).Select(row => new EmployeePreviousCompanyItemDto
            {
                Id = (int)row["PrevCompNo"]!, CompanyName = (string)row["CompanyName"]!, Designation = row["Designation"] as string,
                JoinedOn = Date(row["JoiningDate"])!.Value, LeftOn = Date(row["LeavingDate"])!.Value, LeavingReasonCode = row["Reason"] as string,
                LastAnnualCtc = row["Salary"] as decimal?, Remarks = row["Remarks"] as string
            }).ToList();

        if ((await Db.QueryAsync(connection, null, "SELECT TOP 1 * FROM dbo.EmployeeBankDetail WHERE EmployeeNo = @id AND IsActive = 1 ORDER BY BankDetailNo DESC", id))
            .SingleOrDefault() is { } bank)
        {
            result.BankAccountLast4 = ((string)bank["AccountNumber"]!)[^4..];
            result.Bank = new EmployeeBankWorkspaceDto
            {
                AccountHolderName = fullName, BankName = (string)bank["BankName"]!, BranchName = (string)bank["BranchName"]!, Ifsc = (string)bank["IFSCCode"]!,
                MaskedAccountNumber = $"••••{result.BankAccountLast4}",
                AccountType = (string)bank["AccountType"]! == "Current" ? BankAccountTypes.Current : BankAccountTypes.Savings
            };
        }
        else
        {
            result.Bank.AccountType = "";
        }
        result.Bank.SalaryFormat = e["PaymentType"] as string;

        if ((await Db.QueryAsync(connection, null, """
            SELECT x.*, p.ADName AS EpfAccount, s.ADName AS EsiAccount FROM dbo.EmployeePFESI x
            LEFT JOIN dbo.AllowanceDeduction p ON p.AllowanceDeductionNo = x.EPFAccountNo
            LEFT JOIN dbo.AllowanceDeduction s ON s.AllowanceDeductionNo = x.ESIAccountNo WHERE x.EmployeeNo = @id
            """, id)).SingleOrDefault() is { } pf)
        {
            result.PfEsi = new EmployeePfEsiWorkspaceDto
            {
                PfApplicable = (bool)pf["PFApplicable"]!, PfJoinedOn = Date(pf["PFJoinDate"]), PfScheme = pf["PFScheme"] as string ?? "Govt",
                PfNumber = pf["PFNumber"] as string, UanNumber = pf["UANNumber"] as string, EpfAccountCode = ComponentCode(pf["EpfAccount"]),
                EsiApplicable = (bool)pf["ESIApplicable"]!, EsiNumber = pf["ESINumber"] as string, EsiAccountCode = ComponentCode(pf["EsiAccount"])
            };
        }

        result.Documents = (await Db.QueryAsync(connection, null, """
            SELECT x.*, c.CategoryName FROM dbo.Documents x JOIN dbo.Categories c ON c.CategoryNo = x.CategoryNo
            WHERE x.EmployeeNo = @id AND x.IsActive = 1 ORDER BY x.DocumentNo
            """, id)).Select(row => new EmployeeDocumentItemDto
            {
                Id = (int)row["DocumentNo"]!, DocumentType = (string)row["CategoryName"]!, DocumentNumber = row["ReferenceNumber"] as string,
                IssuedOn = Date(row["IssuedDate"]), ExpiresOn = Date(row["ExpiryDate"]), FileName = (string)row["DocumentTitle"]!,
                PublicUrl = (string)row["FileURL"]!, MediaAssetId = FileStore.IdFromUrl((string)row["FileURL"]!)
            }).ToList();

        if ((await Db.QueryAsync(connection, null, """
            SELECT TOP 1 x.*, l.ReasonName AS Reason FROM dbo.EmployeeLeavingDetail x LEFT JOIN dbo.LeavingReason l ON l.LeavingReasonNo = x.LeavingReasonNo
            WHERE x.EmployeeNo = @id ORDER BY x.LeavingDetailNo DESC
            """, id)).SingleOrDefault() is { } left)
        {
            var leavingDate = Date(left["LeavingDate"])!.Value;
            result.LeavingOn = leavingDate;
            if (left["SettlementType"] as string == "Terminated")
            {
                result.Leaving = new EmployeeLeavingWorkspaceDto
                {
                    IsDismissed = true, DismissDate = leavingDate, DismissRemarks = left["Remarks"] as string, LeavingReasonCode = left["Reason"] as string
                };
            }
            else
            {
                var submitted = Date(left["SubmittedAt"])!.Value;
                result.Leaving = new EmployeeLeavingWorkspaceDto
                {
                    HasLeftOrganization = true, ResignationSubmitDate = submitted, FinalSettlementDate = leavingDate == submitted ? null : leavingDate,
                    LeavingReasonCode = left["Reason"] as string, LeavingRemarks = left["Remarks"] as string
                };
            }
        }
        return result;
    }

    public Task<long> SaveAsync(EmployeeWorkspaceAggregate a, CancellationToken cancellationToken = default) =>
        MasterStore.Translate(() => db.InTransactionAsync(async (connection, transaction) =>
        {
            var w = new Work(connection, transaction);
            var p = a.Personal;
            var draft = a.EmployeeId == 0 ? null : await DraftAsync(connection, transaction, a.EmployeeId);
            var existing = a.EmployeeId == 0 ? null : (await Db.QueryAsync(connection, transaction, """
                SELECT e.EmployeeStatus, e.AadhaarEIDNumber,
                       (SELECT TOP 1 AccountNumber FROM dbo.EmployeeBankDetail b WHERE b.EmployeeNo = e.EmployeeNo AND b.IsActive = 1 ORDER BY b.BankDetailNo DESC) AS Account,
                       CAST(CASE WHEN EXISTS (SELECT 1 FROM dbo.EmployeeLeavingDetail l WHERE l.EmployeeNo = e.EmployeeNo) THEN 1 ELSE 0 END AS bit) AS HadLeft
                FROM dbo.Employee e WITH (UPDLOCK) WHERE e.EmployeeNo = @id
                """, ("@id", a.EmployeeId))).SingleOrDefault() ?? throw new InvalidOperationException("That employee no longer exists.");
            if (a.IsDraft && existing is not null && draft is null)
            {
                throw new InvalidOperationException("This employee has already been submitted. Use Submit to save your changes.");
            }

            // Only the last four digits ever reach the screen, so an untouched number is carried over from storage.
            var aadhaar = a.AadhaarProtected ?? existing?["AadhaarEIDNumber"] as string;
            var account = a.BankAccountNumberProtected ?? draft?.BankAccountNumberProtected ?? existing?["Account"] as string;

            Require(p, aadhaar);
            if (!a.IsDraft)
            {
                RefuseUnstorable(a);
            }

            var values = new Dictionary<string, object?>
            {
                ["EmployeeCode"] = MasterStore.Limit(p.EmployeeNumber, "Employee Code", 20),
                ["FirstName"] = MasterStore.Limit(p.FirstName, "First Name", 60),
                ["LastName"] = MasterStore.Limit(p.LastName, "Last Name", 60),
                ["ProfilePhoto"] = p.AvatarUrl,
                ["OfficialEmail"] = MasterStore.Limit(p.Email, "Email", 150),
                ["OfficialMobile"] = MasterStore.Limit(p.Mobile, "Mobile", 15),
                ["DateOfBirth"] = p.DateOfBirth,
                ["DateOfJoining"] = p.JoinedOn,
                ["GenderNo"] = await w.FindAsync("GenderNo", "dbo.Gender", "GenderCode", p.GenderCode, "Gender"),
                ["BloodGroupNo"] = await w.BloodGroupAsync(p.BloodGroupCode!),
                ["MaritalStatusNo"] = await w.FindAsync("MaritalStatusNo", "dbo.MaritalStatus", "StatusCode", p.MaritalStatusCode, "Marital Status"),
                ["ReligionNo"] = await w.FindAsync("ReligionNo", "dbo.Religion", "ReligionCode", p.ReligionCode, "Religion"),
                ["NationalityNo"] = await w.FindAsync("NationalityNo", "dbo.Nationality", "Code", p.NationalityCode, "Nationality"),
                ["FatherHusbandName"] = MasterStore.Limit(p.FatherName, "Father Name", 100),
                ["FatherOccupationNo"] = await w.FindAsync("OccupationNo", "dbo.Occupation", "OccupationShortName", p.FatherOccupationCode, "Father Occupation"),
                ["MotherName"] = MasterStore.Limit(p.MotherName, "Mother's Name", 100),
                ["MotherOccupationNo"] = await w.FindAsync("OccupationNo", "dbo.Occupation", "OccupationShortName", p.MotherOccupationCode, "Mother Occupation"),
                ["PANNumber"] = p.PanNumber,
                ["AadhaarEIDNumber"] = aadhaar,
                ["VoterID"] = MasterStore.Limit(p.VoterId, "Voter ID", 20),
                ["DepartmentNo"] = await w.FindAsync("DepartmentNo", "dbo.Department", "DepartmentShortName", p.DepartmentCode, "Department"),
                ["SubDepartmentNo"] = await w.SubDepartmentAsync(p.DepartmentCode, p.SubDepartmentCode),
                ["DesignationNo"] = await w.FindAsync("DesignationNo", "dbo.Designation", "Code", p.DesignationCode, "Designation"),
                ["DivisionNo"] = await w.FindAsync("DivisionNo", "dbo.Division", "DivisionShortName", p.DivisionCode, "Division"),
                ["GradeNo"] = await w.GradeAsync(a.Salary.GradeCode),
                ["ReportingManagerNo"] = await w.ManagerAsync(p.ReportingManagerId, a.EmployeeId),
                ["ExcludeFromPayroll"] = a.Salary.ExcludeFromPayroll,
                ["PaymentType"] = Blank(a.Bank.SalaryFormat),
                ["EmployeeStatus"] = Status(a, existing, draft is not null)
            };

            var id = a.EmployeeId;
            if (existing is null)
            {
                values["CreatedBy"] = int.TryParse(a.UpdatedBy, out var user) ? user : null;
                id = await w.InsertAsync("dbo.Employee", values);
            }
            else
            {
                await w.UpdateAsync("dbo.Employee", values, "EmployeeNo", id);
            }

            if (a.IsDraft)
            {
                a.AadhaarProtected = null; // Already in its own column.
                a.BankAccountNumberProtected = account;
                a.BankAccountLast4 = account?[^4..];
                a.Bank.AccountNumber = null;
                a.Bank.MaskedAccountNumber = account is null ? null : $"••••{a.BankAccountLast4}";
                p.AadhaarNumber = null;
                p.AadhaarLast4 = aadhaar![^4..];
                p.Mobile = LocalMobile(p.Mobile);
                await w.ExecuteAsync("""
                    UPDATE dbo.OnboardingWizardDraft SET StepDataJSON = @json, LastSavedAt = GETDATE() WHERE EmployeeNo = @id;
                    IF @@ROWCOUNT = 0 INSERT INTO dbo.OnboardingWizardDraft (EmployeeNo, StepDataJSON) VALUES (@id, @json);
                    """, ("@id", id), ("@json", JsonSerializer.Serialize(a)));
                return id;
            }

            await w.ExecuteAsync(
                "UPDATE dbo.OnboardingWizardDraft SET IsSubmitted = 1, SubmittedAt = GETDATE(), StepDataJSON = NULL WHERE EmployeeNo = @id AND IsSubmitted = 0", ("@id", id));
            await SaveAddressAsync(w, id, "Permanent", p.PermanentAddress);
            await SaveAddressAsync(w, id, "Local", p.SameAsPermanentAddress ? p.PermanentAddress : p.CurrentAddress);
            await SaveEducationAsync(w, id, a.Education);
            await SavePreviousCompaniesAsync(w, id, a.PreviousCompanies);
            await SaveBankAsync(w, id, a.Bank, account);
            await SavePfEsiAsync(w, id, a.PfEsi);
            await SaveDocumentsAsync(w, id, a);
            await SaveLeavingAsync(w, id, a);
            return id;
        }));

    private static void Require(EmployeePersonalWorkspaceDto p, string? aadhaar)
    {
        var missing = new (string Label, bool Missing)[]
        {
            ("Date of Birth", p.DateOfBirth is null), ("Gender", Blank(p.GenderCode) is null), ("Department", Blank(p.DepartmentCode) is null or "UNASSIGNED"),
            ("Designation", Blank(p.DesignationCode) is null), ("Marital Status", Blank(p.MaritalStatusCode) is null), ("Blood Group", Blank(p.BloodGroupCode) is null),
            ("Nationality", Blank(p.NationalityCode) is null), ("Father Name", Blank(p.FatherName) is null), ("Mother's Name", Blank(p.MotherName) is null),
            ("PAN Number", Blank(p.PanNumber) is null), ("Aadhaar Number", aadhaar is null)
        }.Where(item => item.Missing).Select(item => item.Label).ToList();
        if (missing.Count > 0)
        {
            throw new ArgumentException($"The database needs these before an employee or draft can be saved: {string.Join(", ", missing)}.");
        }
    }

    /// <summary>Fields on the form that no table in the script can hold. Drafts keep them, because a draft is the form itself.</summary>
    private static void RefuseUnstorable(EmployeeWorkspaceAggregate a)
    {
        var p = a.Personal;
        var b = a.Bank;
        var s = a.Salary;
        var standard = new EmployeeSalaryWorkspaceDto();
        var filled = new (string Label, bool Filled)[]
        {
            ("Middle Name", Blank(p.MiddleName) is not null), ("Other religion", Blank(p.OtherReligion) is not null),
            ("Spouse Name", Blank(p.SpouseName) is not null), ("Spouse Occupation", Blank(p.SpouseOccupationCode) is not null),
            ("Education CGPA", a.Education.Any(x => x.Cgpa is not null)), ("Education Grade", a.Education.Any(x => Blank(x.GradeLetter) is not null)),
            ("Certification", a.Education.Any(x => Blank(x.CertificationName) is not null || x.CertificationValidTill is not null)),
            ("Previous company Department", a.PreviousCompanies.Any(x => Blank(x.Department) is not null)),
            ("Previous company Employee ID", a.PreviousCompanies.Any(x => Blank(x.PreviousEmployeeId) is not null)),
            ("Previous company Reporting Manager", a.PreviousCompanies.Any(x => Blank(x.ReportingManagerName) is not null)),
            ("Previous company Employment Type other than Permanent", a.PreviousCompanies.Any(x => Blank(x.EmploymentType) is not (null or "Permanent"))),
            ("Previous company Notice not served", a.PreviousCompanies.Any(x => x.NoticeServed == false)),
            ("Transfer Salary Slip By", Blank(b.TransferSalarySlipBy) is not null), ("Salary Account", Blank(b.SalaryAccountCode) is not null),
            ("Advanced Account", Blank(b.AdvancedAccountCode) is not null),
            ("Settlement Date", a.Leaving.IsDismissed && a.Leaving.SettlementDate is not null)
        }.Where(item => item.Filled).Select(item => item.Label).ToList();
        if (filled.Count > 0)
        {
            throw new ArgumentException($"The database has no column for: {string.Join(", ", filled)}. Clear these to submit, or save as a draft.");
        }
        if (s.BasicSalary != 0 || s.Components.Count > 0 || s.ApplyMaxLimit != standard.ApplyMaxLimit || s.EpfOnBasicOnly != standard.EpfOnBasicOnly
            || s.EpfEmployerShareRule != standard.EpfEmployerShareRule)
        {
            throw new ArgumentException("Salary amounts and EPF options are not connected to the new database yet. Leave them unchanged to submit, or save as a draft.");
        }
        if (a.Leaving is { HasLeftOrganization: true, IsDismissed: true })
        {
            throw new ArgumentException("The database keeps one leaving record per employee. Choose either resignation or dismissal.");
        }
    }

    private static string Status(EmployeeWorkspaceAggregate a, Dictionary<string, object?>? existing, bool wasDraft)
    {
        if (a.IsDraft || !a.IsActive)
        {
            return "Inactive";
        }
        // The form has no status field, so saving must not end someone's leave or bring back a deactivated employee.
        var current = existing?["EmployeeStatus"] as string;
        return current is null || wasDraft || (bool)existing!["HadLeft"]! ? "Active" : current;
    }

    private static async Task SaveAddressAsync(Work w, long id, string type, EmployeeAddressItemDto address)
    {
        await w.ExecuteAsync("DELETE FROM dbo.EmployeeAddress WHERE EmployeeNo = @id AND AddressType = @type", ("@id", id), ("@type", type));
        if (new[] { address.Line1, address.Line2, address.CityCode, address.StateCode, address.Pincode }.All(value => Blank(value) is null))
        {
            return;
        }
        var label = type == "Local" ? "Current address" : "Permanent address";
        await w.InsertAsync("dbo.EmployeeAddress", new()
        {
            ["EmployeeNo"] = id, ["AddressType"] = type,
            ["AddressLine1"] = MasterStore.Limit(address.Line1, label, 200) ?? throw new ArgumentException($"{label}: Line 1 is required."),
            ["AddressLine2"] = MasterStore.Limit(address.Line2, label, 200),
            ["CityNo"] = await w.FindAsync("CityNo", "dbo.City", "CityCode", address.CityCode, $"{label} City"),
            ["StateNo"] = await w.FindAsync("StateNo", "dbo.State", "StateCodeSystem", address.StateCode, $"{label} State"),
            ["CountryNo"] = await w.FindAsync("CountryNo", "dbo.Country", "CountryCode", address.CountryCode, $"{label} Country"),
            ["Pincode"] = Blank(address.Pincode)
        });
    }

    private static async Task SaveEducationAsync(Work w, long id, List<EmployeeEducationItemDto> rows)
    {
        await w.ExecuteAsync("DELETE FROM dbo.EmployeeEducation WHERE EmployeeNo = @id", ("@id", id));
        foreach (var row in rows)
        {
            await w.InsertAsync("dbo.EmployeeEducation", new()
            {
                ["EmployeeNo"] = id,
                ["QualificationNo"] = await w.FindAsync("QualificationNo", "dbo.Qualification", "Code", row.QualificationCode, "Qualification"),
                ["EducationLevelNo"] = await w.FindAsync("EducationLevelNo", "dbo.EducationLevel", "Code", row.EducationLevelCode, "Education Level"),
                ["InstituteName"] = MasterStore.Limit(row.Institute, "Institute", 200) ?? throw new ArgumentException("Education: Institute/University Name is required."),
                ["BoardUniversity"] = MasterStore.Limit(row.BoardOrUniversity, "Board/University", 200), ["PassingYear"] = row.PassingYear,
                ["Percentage"] = row.Percentage, ["SpecialisationField"] = MasterStore.Limit(row.Specialisation, "Specialisation", 100), ["IsHighestQual"] = row.IsHighest
            });
        }
    }

    private static async Task SavePreviousCompaniesAsync(Work w, long id, List<EmployeePreviousCompanyItemDto> rows)
    {
        await w.ExecuteAsync("DELETE FROM dbo.EmployeePreviousCompany WHERE EmployeeNo = @id", ("@id", id));
        foreach (var row in rows)
        {
            if (row.LeftOn > DateOnly.FromDateTime(DateTime.Today))
            {
                throw new ArgumentException($"Previous company \"{row.CompanyName}\": the last working date cannot be in the future.");
            }
            await w.InsertAsync("dbo.EmployeePreviousCompany", new()
            {
                ["EmployeeNo"] = id, ["CompanyName"] = MasterStore.Limit(row.CompanyName, "Company", 200) ?? throw new ArgumentException("Previous company: Company is required."),
                ["Designation"] = MasterStore.Limit(row.Designation, "Previous company Designation", 100), ["JoiningDate"] = row.JoinedOn, ["LeavingDate"] = row.LeftOn,
                ["LeavingReasonNo"] = await w.FindAsync("LeavingReasonNo", "dbo.LeavingReason", "Code", row.LeavingReasonCode, "Reason for Leaving"),
                ["Salary"] = row.LastAnnualCtc, ["Remarks"] = MasterStore.Limit(row.Remarks, "Previous company Remarks", 500)
            });
        }
    }

    private static async Task SaveBankAsync(Work w, long id, EmployeeBankWorkspaceDto bank, string? account)
    {
        if (Blank(bank.BankName) is null)
        {
            await w.ExecuteAsync("DELETE FROM dbo.EmployeeBankDetail WHERE EmployeeNo = @id AND IsActive = 1", ("@id", id));
            return;
        }
        var name = (string)(await w.ScalarAsync("SELECT CONCAT(FirstName, ' ', LastName) FROM dbo.Employee WHERE EmployeeNo = @id", ("@id", id)))!;
        if (!string.Equals(Blank(bank.AccountHolderName) ?? name, name, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"The database has no column for a different account holder, so Account Holder Name must be \"{name}\".");
        }
        var values = new Dictionary<string, object?>
        {
            ["EmployeeNo"] = id, ["BankName"] = MasterStore.Limit(bank.BankName, "Bank Name", 100),
            ["BranchName"] = MasterStore.Limit(bank.BranchName, "Branch Name", 100) ?? throw new ArgumentException("Bank Details: the database requires a Branch Name."),
            ["AccountNumber"] = account ?? throw new ArgumentException("Bank Details: enter the account number."), ["IFSCCode"] = bank.Ifsc,
            ["AccountType"] = bank.AccountType switch
            {
                BankAccountTypes.Savings => "Saving", BankAccountTypes.Current => "Current",
                null or "" => throw new ArgumentException("Bank Details: select an Account Type."),
                _ => throw new ArgumentException("Bank Details: the database allows only Savings or Current accounts.")
            }
        };
        var row = await w.ScalarAsync("SELECT TOP 1 BankDetailNo FROM dbo.EmployeeBankDetail WHERE EmployeeNo = @id AND IsActive = 1 ORDER BY BankDetailNo DESC", ("@id", id));
        if (row is null)
        {
            await w.InsertAsync("dbo.EmployeeBankDetail", values);
        }
        else
        {
            await w.UpdateAsync("dbo.EmployeeBankDetail", values, "BankDetailNo", row);
        }
    }

    private static async Task SavePfEsiAsync(Work w, long id, EmployeePfEsiWorkspaceDto pf)
    {
        var values = new Dictionary<string, object?>
        {
            ["PFApplicable"] = pf.PfApplicable, ["PFJoinDate"] = pf.PfJoinedOn, ["PFScheme"] = pf.PfScheme is "Company" ? "Company" : "Govt",
            ["PFNumber"] = MasterStore.Limit(pf.PfNumber, "P.F Number", 30), ["UANNumber"] = Blank(pf.UanNumber),
            ["EPFAccountNo"] = await w.DeductionAsync(pf.EpfAccountCode, "Employee E.P.F Account"),
            ["ESIApplicable"] = pf.EsiApplicable, ["ESINumber"] = Blank(pf.EsiNumber), ["ESIAccountNo"] = await w.DeductionAsync(pf.EsiAccountCode, "Employee ESI Account")
        };
        if (await w.ScalarAsync("SELECT PFESINo FROM dbo.EmployeePFESI WHERE EmployeeNo = @id", ("@id", id)) is { } row)
        {
            await w.UpdateAsync("dbo.EmployeePFESI", values, "PFESINo", row);
        }
        else if (pf.PfApplicable || pf.EsiApplicable)
        {
            values["EmployeeNo"] = id;
            await w.InsertAsync("dbo.EmployeePFESI", values);
        }

        // The script repeats these three on the employee itself.
        await w.UpdateAsync("dbo.Employee", new() { ["UANNumber"] = values["UANNumber"], ["EPFNumber"] = values["PFNumber"], ["ESINumber"] = values["ESINumber"] }, "EmployeeNo", id);
    }

    private async Task SaveDocumentsAsync(Work w, long id, EmployeeWorkspaceAggregate a)
    {
        var kept = a.Documents.Where(item => Blank(item.DocumentType) is not null || Blank(item.PublicUrl) is not null || Blank(item.DocumentNumber) is not null).ToList();
        var known = (await w.QueryAsync("SELECT DocumentNo, FileURL FROM dbo.Documents WHERE EmployeeNo = @id AND IsActive = 1", ("@id", id)))
            .ToDictionary(row => (long)(int)row["DocumentNo"]!, row => (string)row["FileURL"]!);
        foreach (var removed in known.Keys.Except(kept.Select(item => item.Id)))
        {
            // The script marks documents inactive rather than deleting them.
            await w.UpdateAsync("dbo.Documents", new() { ["IsActive"] = false, ["UpdatedAt"] = DateTime.Now }, "DocumentNo", removed);
        }

        foreach (var item in kept)
        {
            var type = Blank(item.DocumentType) ?? throw new ArgumentException("Documents: choose a Document Type.");
            var category = await w.ScalarAsync("SELECT TOP 1 CategoryNo FROM dbo.Categories WHERE CategoryName = @type OR CategoryCode = @type", ("@type", type))
                ?? throw new ArgumentException($"Documents: \"{type}\" is not in the Document Category master.");
            var values = new Dictionary<string, object?>
            {
                ["CategoryNo"] = category, ["ReferenceNumber"] = MasterStore.Limit(item.DocumentNumber, "Document ID", 100),
                ["IssuedDate"] = item.IssuedOn, ["ExpiryDate"] = item.ExpiresOn
            };
            var isKnown = known.TryGetValue(item.Id, out var storedUrl);
            if (!isKnown || storedUrl != item.PublicUrl)
            {
                var file = FileStore.IdFromUrl(item.PublicUrl) is { } fileId ? files.Find(fileId) : null;
                if (file is null)
                {
                    throw new ArgumentException($"Documents: choose a file for {type}.");
                }
                var extension = Path.GetExtension(file.StoredFileName).TrimStart('.').ToUpperInvariant();
                if (extension is not ("PDF" or "JPG" or "PNG"))
                {
                    throw new ArgumentException($"Documents: the database allows only PDF, JPG or PNG files ({type}).");
                }
                var kilobytes = (int)((file.Length + 1023) / 1024);
                if (kilobytes > MaxDocumentKb)
                {
                    throw new ArgumentException($"Documents: files can be at most 5 MB ({type}).");
                }
                values["FileURL"] = item.PublicUrl;
                values["FileType"] = extension;
                values["FileSizeKB"] = kilobytes;
                values["DocumentTitle"] = Path.GetFileName(item.FileName ?? type) is { Length: > 200 } longName ? longName[..200] : Path.GetFileName(item.FileName ?? type);
            }
            if (isKnown)
            {
                values["UpdatedAt"] = DateTime.Now;
                await w.UpdateAsync("dbo.Documents", values, "DocumentNo", item.Id);
            }
            else
            {
                values["EmployeeNo"] = id;
                values["UploadedByID"] = int.TryParse(a.UpdatedBy, out var user) ? user : null;
                await w.InsertAsync("dbo.Documents", values);
            }
        }
    }

    private static async Task SaveLeavingAsync(Work w, long id, EmployeeWorkspaceAggregate a)
    {
        var leaving = a.Leaving;
        var row = await w.ScalarAsync("SELECT TOP 1 LeavingDetailNo FROM dbo.EmployeeLeavingDetail WHERE EmployeeNo = @id ORDER BY LeavingDetailNo DESC", ("@id", id));
        if (!leaving.HasLeftOrganization && !leaving.IsDismissed)
        {
            if (row is not null)
            {
                await w.ExecuteAsync("DELETE FROM dbo.EmployeeLeavingDetail WHERE EmployeeNo = @id", ("@id", id));
            }
            return;
        }
        var values = new Dictionary<string, object?>
        {
            ["EmployeeNo"] = id, ["LeavingDate"] = a.LeavingOn, ["SettlementType"] = leaving.IsDismissed ? "Terminated" : "Resigned",
            // The Leaving tab offers reasons by name, unlike the previous-company form, which uses codes.
            ["LeavingReasonNo"] = Blank(leaving.LeavingReasonCode) is not { } reason ? null
                : await w.ScalarAsync("SELECT TOP 1 LeavingReasonNo FROM dbo.LeavingReason WHERE ReasonName = @reason OR Code = @reason ORDER BY CASE WHEN ReasonName = @reason THEN 0 ELSE 1 END", ("@reason", reason))
                  ?? throw new ArgumentException($"\"{reason}\" is not in the Leaving Reason master. Choose one from the list, or add it there first."),
            ["Remarks"] = MasterStore.Limit(leaving.IsDismissed ? leaving.DismissRemarks : leaving.LeavingRemarks, "Leaving Remarks", 500),
            ["SubmittedByNo"] = int.TryParse(a.UpdatedBy, out var user) ? await w.ScalarAsync("SELECT EmployeeNo FROM dbo.Users WHERE UserNo = @user", ("@user", user)) : null
        };
        if (!leaving.IsDismissed && leaving.ResignationSubmitDate is { } submitted)
        {
            values["SubmittedAt"] = submitted.ToDateTime(TimeOnly.MinValue);
        }
        if (row is null)
        {
            await w.InsertAsync("dbo.EmployeeLeavingDetail", values);
        }
        else
        {
            await w.UpdateAsync("dbo.EmployeeLeavingDetail", values, "LeavingDetailNo", row);
        }
    }

    private static async Task<EmployeeWorkspaceAggregate?> DraftAsync(SqlConnection connection, SqlTransaction? transaction, long id) =>
        await Db.ScalarAsync(connection, transaction, "SELECT StepDataJSON FROM dbo.OnboardingWizardDraft WHERE EmployeeNo = @id AND IsSubmitted = 0", ("@id", id)) is string json
            ? JsonSerializer.Deserialize<EmployeeWorkspaceAggregate>(json)
            : null;

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static DateOnly? Date(object? value) => value is DateTime date ? DateOnly.FromDateTime(date) : null;

    private static string? GradeCode(object? shortName) => shortName is string text ? MasterStore.CodeOf(text) : null;

    private static string? ComponentCode(object? name) => name is string text ? MasterStore.CodeOf(text) : null;

    /// <summary>The form takes a bare 10-digit number; storage keeps the country code.</summary>
    private static string LocalMobile(string? phone) => phone is { Length: 13 } && phone.StartsWith("+91", StringComparison.Ordinal) ? phone[3..] : phone ?? "";

    private static bool SameAddress(EmployeeAddressItemDto a, EmployeeAddressItemDto b) =>
        (a.Line1, a.Line2, a.CityCode, a.StateCode, a.CountryCode, a.Pincode) == (b.Line1, b.Line2, b.CityCode, b.StateCode, b.CountryCode, b.Pincode);

    /// <summary>One transaction's statements. Table and column names passed in are always constants from this file.</summary>
    private sealed class Work(SqlConnection connection, SqlTransaction transaction)
    {
        public Task<object?> ScalarAsync(string sql, params (string, object?)[] args) => Db.ScalarAsync(connection, transaction, sql, args);

        public Task<int> ExecuteAsync(string sql, params (string, object?)[] args) => Db.ExecuteAsync(connection, transaction, sql, args);

        public Task<List<Dictionary<string, object?>>> QueryAsync(string sql, params (string, object?)[] args) => Db.QueryAsync(connection, transaction, sql, args);

        public async Task<long> InsertAsync(string table, Dictionary<string, object?> values) => Convert.ToInt64(await ScalarAsync($"""
            INSERT INTO {table} ({string.Join(", ", values.Keys)}) VALUES ({string.Join(", ", values.Keys.Select(name => "@" + name))});
            SELECT CAST(SCOPE_IDENTITY() AS bigint);
            """, values.Select(pair => ("@" + pair.Key, pair.Value)).ToArray()), CultureInfo.InvariantCulture);

        public Task UpdateAsync(string table, Dictionary<string, object?> values, string key, object id) => ExecuteAsync(
            $"UPDATE {table} SET {string.Join(", ", values.Keys.Select(name => $"{name} = @{name}"))} WHERE {key} = @rowKey",
            [.. values.Select(pair => ("@" + pair.Key, pair.Value)), ("@rowKey", id)]);

        public async Task<object?> FindAsync(string column, string table, string codeColumn, string? code, string label) => Blank(code) is not { } text ? null
            : await ScalarAsync($"SELECT TOP 1 {column} FROM {table} WHERE {codeColumn} = @code", ("@code", text)) ?? throw new ArgumentException($"{label} was not found.");

        public async Task<object?> SubDepartmentAsync(string department, string? code) => Blank(code) is not { } text ? null
            : await ScalarAsync("""
                SELECT b.SubDepartmentNo FROM dbo.SubDepartment b JOIN dbo.Department d ON d.DepartmentNo = b.DepartmentNo
                WHERE d.DepartmentShortName = @department AND CONCAT(d.DepartmentShortName, '_', b.SubDepartmentCode) = @code
                """, ("@department", department), ("@code", text)) ?? throw new ArgumentException("Sub-Department does not belong to the chosen department.");

        public Task<object?> BloodGroupAsync(string code) => ByNameAsync("BloodGroupNo", "BloodGroup", "dbo.BloodGroup", MasterStore.BloodGroupCode, code, "Blood Group");

        public async Task<object?> GradeAsync(string? code) => Blank(code) is not { } text ? null
            : await ByNameAsync("GradeNo", "GradeShortName", "dbo.Grade", MasterStore.CodeOf, text, "Grade");

        public async Task<object?> DeductionAsync(string? code, string label) => Blank(code) is not { } text ? null
            : await ByNameAsync("AllowanceDeductionNo", "ADName", "dbo.AllowanceDeduction", MasterStore.CodeOf, text, label);

        public async Task<object?> ManagerAsync(string? manager, long employee)
        {
            if (Blank(manager) is not { } text)
            {
                return null;
            }
            if (!int.TryParse(text, out var id) || await ScalarAsync("SELECT 1 FROM dbo.Employee WHERE EmployeeNo = @id", ("@id", id)) is null)
            {
                throw new ArgumentException("Reporting manager was not found.");
            }
            for (int? next = id; next is not null; next = (int?)await ScalarAsync("SELECT ReportingManagerNo FROM dbo.Employee WHERE EmployeeNo = @id", ("@id", next)))
            {
                if (next == employee)
                {
                    throw new ArgumentException("That manager already reports to this employee.");
                }
            }
            return id;
        }

        // These lists have no code column that the screens can use, so the code is made from the name.
        private async Task<object?> ByNameAsync(string column, string nameColumn, string table, Func<string, string> codeOf, string code, string label) =>
            (await QueryAsync($"SELECT {column} AS Id, {nameColumn} AS Name FROM {table}")).FirstOrDefault(row => codeOf((string)row["Name"]!) == code)?["Id"]
            ?? throw new ArgumentException($"{label} was not found.");
    }
}
