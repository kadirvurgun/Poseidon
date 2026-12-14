using System.Text.Json;
using Poseidon.Api;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// MD-03 equipment types without a database: the command contracts (the code is fixed after create; unknown members are refused),
// the registered audit vocabulary of every command and refusal, and the equipment command staying compatible with older clients.
public sealed class EquipmentTypeContractTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    [Fact]
    [Trait("Requirement", "MD-03")]
    public void Update_command_has_no_code_member_and_refuses_one()
    {
        Assert.DoesNotContain(typeof(EquipmentTypeUpdateCommand).GetProperties(), p => p.Name == "Code");
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<EquipmentTypeUpdateCommand>("""{"code":"NEW","name":"FICTIONAL","expectedVersion":3}""", Web));
        var update = JsonSerializer.Deserialize<EquipmentTypeUpdateCommand>("""{"name":"FICTIONAL","category":null,"description":null,"expectedVersion":3}""", Web)!;
        Assert.Equal(("FICTIONAL", (uint?)3), (update.Name, update.ExpectedVersion));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<EquipmentTypeCreateCommand>("""{"code":"A","name":"B","tenantId":"x"}""", Web));
    }

    [Fact]
    [Trait("Requirement", "MD-03")]
    public void Every_command_action_and_refusal_code_is_registered()
    {
        foreach (var action in new[] { "EquipmentTypeRead", "EquipmentTypeCreate", "EquipmentTypeUpdate", "EquipmentTypeStatusChange", "EquipmentTypeDelete" })
            foreach (var code in new[] { "Attempted", "Success", "Invalid", "NotFound", "permission_denied", "csrf_invalid", "invalid_request", "validation_failed",
                "invalid_idempotency_key", "idempotency_key_reused", "resource_not_found", "version_conflict", "status_unchanged", "resource_in_use",
                "duplicate_code", "service_unavailable" })
                Assert.True(SecurityEventCodes.Allows(action, code), action + "/" + code);
        // The equipment save refuses a deactivated or unknown type with registered codes (an unregistered code would answer 503).
        foreach (var code in new[] { "equipment_type_inactive", "linked_resource_unavailable", "validation_failed" })
            Assert.True(SecurityEventCodes.Allows("EquipmentSave", code), code);
    }

    [Fact]
    [Trait("Requirement", "MD-03")]
    public void Equipment_command_without_a_type_still_binds_and_a_type_id_binds_when_sent()
    {
        var id = Guid.NewGuid();
        var legacy = JsonSerializer.Deserialize<EquipmentCommand>($$"""{"id":"{{id}}","baseVersion":null,"parentId":null,"code":"ME-1","name":"FICTIONAL","level":"Equipment","systemFamily":null,"equipmentType":"Pump","criticality":null,"maker":null,"model":null,"serialNumber":null,"location":null,"commissionDate":null,"responsibleRoleId":null,"notes":null}""", Web)!;
        Assert.Null(legacy.EquipmentTypeId);
        Assert.True(TechnicalEndpoints.ValidEquipmentInput(legacy));
        var type = Guid.NewGuid();
        var chosen = JsonSerializer.Deserialize<EquipmentCommand>($$"""{"id":"{{id}}","baseVersion":null,"parentId":null,"code":"ME-1","name":"FICTIONAL","level":"Equipment","systemFamily":null,"equipmentType":null,"criticality":null,"maker":null,"model":null,"serialNumber":null,"location":null,"commissionDate":null,"responsibleRoleId":null,"notes":null,"equipmentTypeId":"{{type}}"}""", Web)!;
        Assert.Equal(type, chosen.EquipmentTypeId);
    }
    [Fact]
    [Trait("Requirement", "MD-04")]
    public void Part_catalog_commands_bind_an_optional_type_id_and_register_the_link_refusals()
    {
        // An older client without equipmentTypeId still binds; a type id binds when sent; unknown members stay refused.
        var legacy = JsonSerializer.Deserialize<PartCatalogUpdateCommand>("""{"code":"F-1","name":"FICTIONAL","unit":"pcs","equipmentType":"Pump","expectedVersion":3}""", Web)!;
        Assert.Equal(("Pump", (Guid?)null), (legacy.EquipmentType, legacy.EquipmentTypeId));
        var type = Guid.NewGuid();
        var chosen = JsonSerializer.Deserialize<PartCatalogCreateCommand>($$"""{"code":"F-1","name":"FICTIONAL","unit":"pcs","equipmentTypeId":"{{type}}"}""", Web)!;
        Assert.Equal(type, chosen.EquipmentTypeId);
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<PartCatalogCreateCommand>("""{"code":"F-1","name":"B","unit":"pcs","equipmentTypeLinkState":"Linked"}""", Web));
        foreach (var action in new[] { "PartCatalogCreate", "PartCatalogUpdate" })
            foreach (var code in new[] { "equipment_type_inactive", "linked_resource_unavailable", "validation_failed" })
                Assert.True(SecurityEventCodes.Allows(action, code), action + "/" + code);
    }
}
