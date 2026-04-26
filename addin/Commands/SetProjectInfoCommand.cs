using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using RevitMcp.AddIn.Dispatching;

namespace RevitMcp.AddIn.Commands;

/// <summary>
/// Lee y escribe los datos de información del proyecto (ProjectInformation):
/// nombre, número, dirección, cliente, estado del proyecto, fecha de emisión,
/// etc. Estos aparecen automáticamente en los cajetines que los referencian.
///
/// Parámetros:
///   name           (string) — nombre del proyecto.
///   number         (string) — número de proyecto.
///   address        (string) — dirección.
///   client_name    (string) — nombre del cliente.
///   project_status (string) — estado (Diseño, Construcción, etc.).
///   issue_date     (string) — fecha de emisión.
///   author         (string) — autor principal.
///   organization_name (string) — nombre de la organización/empresa.
///   organization_description (string) — descripción de la organización.
///   building_name  (string) — nombre del edificio.
/// </summary>
public sealed class SetProjectInfoCommand : IRevitCommand
{
    public string Name => "set_project_info";

    public object Execute(UIApplication application, JsonElement arguments)
    {
        var doc = application.ActiveUIDocument?.Document
            ?? throw new InvalidOperationException("No active document.");

        var info     = doc.ProjectInformation;
        var warnings = new List<string>();
        var applied  = new List<string>();

        using var tx = new Transaction(doc, "MCP — Set Project Info");
        tx.Start();

        // Propiedades nativas de ProjectInformation (directas, no por nombre)
        if (arguments.TryGetProperty("name", out var np) && np.GetString() is string pName)
        {
            try { info.Name = pName; applied.Add("name"); }
            catch (Exception ex) { warnings.Add($"name: {ex.Message}"); }
        }
        if (arguments.TryGetProperty("number", out var nup) && nup.GetString() is string pNum)
        {
            try { info.Number = pNum; applied.Add("number"); }
            catch (Exception ex) { warnings.Add($"number: {ex.Message}"); }
        }
        if (arguments.TryGetProperty("address", out var ap) && ap.GetString() is string addr)
        {
            try { info.Address = addr; applied.Add("address"); }
            catch (Exception ex) { warnings.Add($"address: {ex.Message}"); }
        }
        if (arguments.TryGetProperty("client_name", out var cp) && cp.GetString() is string client)
        {
            try { info.ClientName = client; applied.Add("client_name"); }
            catch (Exception ex) { warnings.Add($"client_name: {ex.Message}"); }
        }
        if (arguments.TryGetProperty("project_status", out var sp) && sp.GetString() is string status)
        {
            try { info.Status = status; applied.Add("project_status"); }
            catch (Exception ex) { warnings.Add($"project_status: {ex.Message}"); }
        }
        if (arguments.TryGetProperty("issue_date", out var dp) && dp.GetString() is string issueDate)
        {
            try { info.IssueDate = issueDate; applied.Add("issue_date"); }
            catch (Exception ex) { warnings.Add($"issue_date: {ex.Message}"); }
        }
        if (arguments.TryGetProperty("author", out var authP) && authP.GetString() is string author)
        {
            try { info.Author = author; applied.Add("author"); }
            catch (Exception ex) { warnings.Add($"author: {ex.Message}"); }
        }
        if (arguments.TryGetProperty("organization_name", out var orgNp) && orgNp.GetString() is string orgName)
        {
            try { info.OrganizationName = orgName; applied.Add("organization_name"); }
            catch (Exception ex) { warnings.Add($"organization_name: {ex.Message}"); }
        }
        if (arguments.TryGetProperty("organization_description", out var orgDp) && orgDp.GetString() is string orgDesc)
        {
            try { info.OrganizationDescription = orgDesc; applied.Add("organization_description"); }
            catch (Exception ex) { warnings.Add($"organization_description: {ex.Message}"); }
        }
        if (arguments.TryGetProperty("building_name", out var bnp) && bnp.GetString() is string buildingName)
        {
            try { info.BuildingName = buildingName; applied.Add("building_name"); }
            catch (Exception ex) { warnings.Add($"building_name: {ex.Message}"); }
        }

        tx.Commit();

        return new
        {
            status   = "done",
            applied,
            current  = new
            {
                name                     = info.Name,
                number                   = info.Number,
                address                  = info.Address,
                client_name              = info.ClientName,
                project_status           = info.Status,
                issue_date               = info.IssueDate,
                author                   = info.Author,
                organization_name        = info.OrganizationName,
                organization_description = info.OrganizationDescription,
                building_name            = info.BuildingName
            },
            warnings = warnings.Count > 0 ? warnings : null
        };
    }
}
