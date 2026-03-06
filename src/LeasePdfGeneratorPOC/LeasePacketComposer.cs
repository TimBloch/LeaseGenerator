using System.Globalization;
using System.Text.RegularExpressions;

namespace LeasePdfGeneratorPOC;

public static class LeasePacketComposer
{
    private static string S(object? v) => v?.ToString()?.Trim() ?? "";

    private static string Money(object? v)
    {
        if (v is null) return "";
        var dec = Convert.ToDecimal(v, CultureInfo.InvariantCulture);
        return dec.ToString("0.00", CultureInfo.InvariantCulture);
    }

    private static string DateLong(object? v)
    {
        if (v is null) return "";
        var dt = Convert.ToDateTime(v, CultureInfo.InvariantCulture);
        return dt.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Parse address string into components: street number, name, city, state, zip, unit
    /// Assumptions: typical US address format like "123 Main St Apt 5, Springfield, IL 62701"
    /// </summary>
    private static (string streetNum, string streetName, string streetType, string unit, string city, string state, string zip) ParseAddress(string addr)
    {
        if (string.IsNullOrWhiteSpace(addr))
            return ("", "", "", "", "", "", "");

        addr = addr.Trim();
        var streetNum = "";
        var streetName = "";
        var streetType = "";
        var unit = "";
        var city = "";
        var state = "";
        var zip = "";

        // Extract zip code (last word if 5-digit)
        var zipMatch = Regex.Match(addr, @"\b(\d{5})(-\d{4})?\s*$");
        if (zipMatch.Success)
        {
            zip = zipMatch.Groups[1].Value;
            addr = addr[..zipMatch.Index].Trim();
        }

        // Extract state (look for 2-letter state before city, or after comma)
        var stateMatch = Regex.Match(addr, @"\b([A-Z]{2})\s*$");
        if (stateMatch.Success)
        {
            state = stateMatch.Groups[1].Value;
            addr = addr[..stateMatch.Index].Trim();
        }

        // Split on comma to separate main address from city/state/zip
        var parts = addr.Split(',');
        var mainAddr = parts[0].Trim();
        if (parts.Length > 1)
            city = parts[1].Trim();

        // Extract unit from main address (Apt, Suite, Unit, etc.)
        var unitMatch = Regex.Match(mainAddr, @"\b(?:Apt|Suite|Unit|#)\s*([A-Za-z0-9\-]+)", RegexOptions.IgnoreCase);
        if (unitMatch.Success)
        {
            unit = unitMatch.Groups[1].Value;
            mainAddr = mainAddr[..unitMatch.Index].Trim();
        }

        // Extract street number and name
        var streetMatch = Regex.Match(mainAddr, @"^(\d+)\s+(.+)$");
        if (streetMatch.Success)
        {
            streetNum = streetMatch.Groups[1].Value;
            var rest = streetMatch.Groups[2].Value.Trim();

            // Extract street type (St, Ave, Rd, Blvd, etc.)
            var typeMatch = Regex.Match(rest, @"\b(St|Avenue|Ave|Road|Rd|Boulevard|Blvd|Drive|Dr|Lane|Ln|Court|Ct|Circle|Cir|Terrace|Ter|Parkway|Pkwy|Way|Trail|Trls|Place|Pl)\b", RegexOptions.IgnoreCase);
            if (typeMatch.Success)
            {
                streetType = typeMatch.Value;
                streetName = rest[..typeMatch.Index].Trim();
            }
            else
            {
                streetName = rest;
            }
        }

        return (streetNum, streetName, streetType, unit, city, state, zip);
    }

    /// <summary>
    /// Parse phone number into formatted components
    /// Extracts area code, exchange, line number from various formats
    /// </summary>
    private static (string phone, string areaCode, string exchange, string lineNum) ParsePhone(string phoneStr)
    {
        if (string.IsNullOrWhiteSpace(phoneStr))
            return ("", "", "", "");

        phoneStr = phoneStr.Trim();
        
        // Extract just the digits
        var digits = Regex.Replace(phoneStr, @"\D", "");
        if (digits.Length < 10)
            return (phoneStr, "", "", "");

        // Take last 10 digits
        digits = digits[^10..];
        
        var areaCode = digits[..3];
        var exchange = digits[3..6];
        var lineNum = digits[6..10];
        
        var formatted = $"({areaCode}) {exchange}-{lineNum}";
        return (formatted, areaCode, exchange, lineNum);
    }

    public static LeasePacket Compose(
        int leaseId,
        dynamic lease,
        dynamic property,
        dynamic? landlord,
        List<dynamic> tenants,
        List<dynamic> pets)
    {
        var tenantNames = string.Join(" and ",
            tenants.Select(t => S((object?)t.FullName))
                   .Where(n => !string.IsNullOrWhiteSpace(n)));

        var landlordName = landlord is null ? "" : S((object?)landlord.FullName);
        var landlordAddr = landlord is null ? "" : S((object?)landlord.MailingAddress);

        string landlordNameAddress = string.Join(" ", new[] { landlordName, landlordAddr }.Where(x => !string.IsNullOrWhiteSpace(x)));

        // Property address - parse into components
        string premisesAddress = S((object?)property.Address);
        var premisesParts = ParseAddress(premisesAddress);
        var premStreetNum = premisesParts.streetNum;
        var premStreetName = premisesParts.streetName;
        var premStreetType = premisesParts.streetType;
        var premUnit = premisesParts.unit;
        var premCity = premisesParts.city;
        var premState = premisesParts.state;
        var premZip = premisesParts.zip;

        // Parse landlord phone
        string landlordPhone = landlord is null ? "" : S((object?)landlord.Phone);
        var landlordPhoneParts = ParsePhone(landlordPhone);
        var landlordPhoneFormatted = landlordPhoneParts.phone;
        var landlordAreaCode = landlordPhoneParts.areaCode;
        var landlordExchange = landlordPhoneParts.exchange;
        var landlordLineNum = landlordPhoneParts.lineNum;

        // Parse tenant phone
        string tenantPhoneStr = tenants.FirstOrDefault() is null ? "" : S((object?)tenants.First().Phone);
        var tenantPhoneParts = ParsePhone(tenantPhoneStr);
        var tenantPhoneFormatted = tenantPhoneParts.phone;
        var tenantAreaCode = tenantPhoneParts.areaCode;
        var tenantExchange = tenantPhoneParts.exchange;
        var tenantLineNum = tenantPhoneParts.lineNum;

        // Parse dates to components
        DateTime startDt = DateTime.MinValue;
        DateTime endDt = DateTime.MinValue;
        try
        {
            startDt = Convert.ToDateTime(lease.StartDate, CultureInfo.InvariantCulture);
            endDt = Convert.ToDateTime(lease.EndDate, CultureInfo.InvariantCulture);
        }
        catch { }

        // Pets: prefer a single description string
        var petDesc = string.Join(", ",
            pets.Select(p => S((object?)p.Description))
                .Where(x => !string.IsNullOrWhiteSpace(x)));

        var packet = new LeasePacket
        {
            LeaseId = leaseId,
            Values = new Dictionary<string, string>
            {
                // Landlord info
                ["Landlord.NameAddress"] = landlordNameAddress,
                ["Landlord.Email"] = landlord is null ? "" : S((object?)landlord.Email),
                ["Landlord.Phone"] = landlordPhoneFormatted,
                ["Landlord.AreaCode"] = landlordAreaCode,
                ["Landlord.Exchange"] = landlordExchange,
                ["Landlord.LineNumber"] = landlordLineNum,

                // Tenant info
                ["Tenant.Names"] = tenantNames,
                ["Tenant.Email"] = tenants.FirstOrDefault() is null ? "" : S((object?)tenants.First().Email),
                ["Tenant.Phone"] = tenantPhoneFormatted,
                ["Tenant.AreaCode"] = tenantAreaCode,
                ["Tenant.Exchange"] = tenantExchange,
                ["Tenant.LineNumber"] = tenantLineNum,

                // Premises address - combined and components
                ["Premises.AddressLine"] = premisesAddress,
                ["Premises.FullAddress"] = premisesAddress,
                ["Premises.StreetNumber"] = premStreetNum,
                ["Premises.StreetName"] = premStreetName,
                ["Premises.StreetName1"] = premStreetName,
                ["Premises.StreetName2"] = "",
                ["Premises.StreetType"] = premStreetType,
                ["Premises.UnitDesignator"] = premUnit,
                ["Premises.City"] = premCity,
                ["Premises.State"] = premState,
                ["Premises.Zip"] = premZip,
                ["Premises.Occupants"] = tenantNames,
                ["Premises.IncludedItems"] = "",

                // Term dates - combined and components
                ["Term.StartDate"] = DateLong((object?)lease.StartDate),
                ["Term.StartMonth"] = startDt != DateTime.MinValue ? startDt.Month.ToString("D2") : "",
                ["Term.StartDay"] = startDt != DateTime.MinValue ? startDt.Day.ToString("D2") : "",
                ["Term.StartYear"] = startDt != DateTime.MinValue ? startDt.Year.ToString() : "",

                ["Term.EndDate"] = DateLong((object?)lease.EndDate),
                ["Term.EndMonth"] = endDt != DateTime.MinValue ? endDt.Month.ToString("D2") : "",
                ["Term.EndDay"] = endDt != DateTime.MinValue ? endDt.Day.ToString("D2") : "",
                ["Term.EndYear"] = endDt != DateTime.MinValue ? endDt.Year.ToString() : "",

                // Rent info
                ["Rent.InstallmentAmount"] = Money((object?)lease.RentAmount),
                ["Rent.Amount"] = Money((object?)lease.RentAmount),
                ["Rent.DueDayText"] = S((object?)lease.RentDueDay),

                // Fees
                ["Fees.LateFeeAmount"] = Money((object?)lease.LateFeeAmount),
                ["Fees.LateFeeGraceDays"] = S((object?)lease.LateFeeGraceDays),

                // Deposits
                ["Deposits.SecurityDeposit"] = Money((object?)lease.SecurityDeposit),
                ["Deposits.PetDeposit"] = Money((object?)lease.PetDeposit),

                // Options & utilities
                ["Options.PetsDescription"] = petDesc,
                ["Utilities.LandlordPaysExcept"] = S((object?)lease.UtilitiesLandlordPays),

                // Maintenance contact
                ["Maintenance.ContactName"] = S((object?)lease.MaintenanceContactName),
                ["Maintenance.ContactAddress"] = S((object?)lease.MaintenanceContactAddress),
                ["Maintenance.ContactPhone"] = S((object?)lease.MaintenanceContactPhone),
            },
            Flags = new Dictionary<string, bool>
            {
                ["Options.PetsAllowed"] = Convert.ToInt32(lease.PetsAllowed) == 1,
                ["Fees.LateFeeEnabled"] = lease.LateFeeAmount is not null && Convert.ToDecimal(lease.LateFeeAmount, CultureInfo.InvariantCulture) > 0m
            }
        };

        return packet;
    }
}
