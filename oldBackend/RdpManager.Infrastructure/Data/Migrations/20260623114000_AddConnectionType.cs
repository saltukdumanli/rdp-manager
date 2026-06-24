using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RdpManager.Infrastructure.Data.Migrations
{
    [Migration("20260623114000_AddConnectionType")]
    public partial class AddConnectionType : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Type",
                table: "Connections",
                type: "TEXT",
                maxLength: 24,
                nullable: false,
                defaultValue: "Rdp");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Type",
                table: "Connections");
        }
    }
}
