using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RdpManager.Infrastructure.Data.Migrations
{
    [Migration("20260624103000_AddFullscreenFloatbar")]
    public partial class AddFullscreenFloatbar : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "EnableFullscreenFloatbar",
                table: "ConnectionDisplaySettings",
                type: "INTEGER",
                nullable: false,
                defaultValue: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "EnableFullscreenFloatbar",
                table: "ConnectionDisplaySettings");
        }
    }
}
