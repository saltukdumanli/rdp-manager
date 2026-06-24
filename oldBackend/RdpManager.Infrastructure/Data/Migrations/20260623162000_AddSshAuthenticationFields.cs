using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RdpManager.Infrastructure.Data.Migrations
{
    [Migration("20260623162000_AddSshAuthenticationFields")]
    public partial class AddSshAuthenticationFields : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "SshAuthenticationType",
                table: "Connections",
                type: "TEXT",
                maxLength: 32,
                nullable: false,
                defaultValue: "Password");

            migrationBuilder.AddColumn<string>(
                name: "SshPrivateKeyPath",
                table: "Connections",
                type: "TEXT",
                maxLength: 2048,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SshCertificatePath",
                table: "Connections",
                type: "TEXT",
                maxLength: 2048,
                nullable: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SshAuthenticationType",
                table: "Connections");

            migrationBuilder.DropColumn(
                name: "SshPrivateKeyPath",
                table: "Connections");

            migrationBuilder.DropColumn(
                name: "SshCertificatePath",
                table: "Connections");
        }
    }
}
