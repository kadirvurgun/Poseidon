using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DigitalAssetInventory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_CyberAsset_Values",
                schema: "cyber",
                table: "CyberAssets");

            migrationBuilder.AddColumn<string>(
                name: "ConnectionState",
                schema: "cyber",
                table: "CyberAssets",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DeviceClass",
                schema: "cyber",
                table: "CyberAssets",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "LastVerifiedOn",
                schema: "cyber",
                table: "CyberAssets",
                type: "date",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_CyberAsset_Values",
                schema: "cyber",
                table: "CyberAssets",
                sql: "\"State\" IN ('DECLARED','RETIRED') AND \"Criticality\" IN ('UNKNOWN','LOW','MEDIUM','HIGH','CRITICAL') AND (\"ItOt\" IS NULL OR \"ItOt\" IN ('IT','OT','INTEGRATED')) AND \"Revision\">0 AND num_nonnulls(\"VesselId\",\"CompanyId\")=1 AND (\"EquipmentId\" IS NULL OR \"VesselId\" IS NOT NULL) AND \"Code\" ~ '^[A-Z0-9_-]{2,40}$' AND length(btrim(\"Name\"))>0 AND (\"DeviceClass\" IS NULL OR \"DeviceClass\" IN ('NETWORK_DEVICE','SERVER','WORKSTATION','OT_CONTROLLER','NAVIGATION','COMMUNICATION','SATELLITE_TERMINAL','OTHER')) AND (\"ConnectionState\" IS NULL OR \"ConnectionState\" IN ('CONNECTED','DISCONNECTED','STANDALONE'))");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_CyberAsset_Values",
                schema: "cyber",
                table: "CyberAssets");

            migrationBuilder.DropColumn(
                name: "ConnectionState",
                schema: "cyber",
                table: "CyberAssets");

            migrationBuilder.DropColumn(
                name: "DeviceClass",
                schema: "cyber",
                table: "CyberAssets");

            migrationBuilder.DropColumn(
                name: "LastVerifiedOn",
                schema: "cyber",
                table: "CyberAssets");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CyberAsset_Values",
                schema: "cyber",
                table: "CyberAssets",
                sql: "\"State\" IN ('DECLARED','RETIRED') AND \"Criticality\" IN ('UNKNOWN','LOW','MEDIUM','HIGH','CRITICAL') AND (\"ItOt\" IS NULL OR \"ItOt\" IN ('IT','OT','INTEGRATED')) AND \"Revision\">0 AND num_nonnulls(\"VesselId\",\"CompanyId\")=1 AND (\"EquipmentId\" IS NULL OR \"VesselId\" IS NOT NULL) AND \"Code\" ~ '^[A-Z0-9_-]{2,40}$' AND length(btrim(\"Name\"))>0");
        }
    }
}
