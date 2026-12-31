using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Content.Server.Database.Migrations.Postgres
{
    [DbContext(typeof(PostgresServerDbContext))]
    [Migration("20261231120005_StarterCharge")]
    public sealed class StarterCharge : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE profile SET bank_balance = 25000 WHERE bank_balance < 25000 AND EXISTS (SELECT 1 FROM preference p WHERE p.preference_id = profile.preference_id AND p.selected_character_slot = profile.slot);");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
