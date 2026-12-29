using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Content.Server.Database.Migrations.Postgres
{
    [DbContext(typeof(PostgresServerDbContext))]
    [Migration("20261229200005_FrozenCredits")]
    public sealed class FrozenCredits : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("CREATE TABLE luam_frozen_balance AS SELECT profile_id, preference_id, slot, char_name, bank_balance FROM profile WHERE bank_balance <> 0;");
            migrationBuilder.Sql("CREATE TABLE luam_frozen_savings AS SELECT preference_id, user_id, mono_coins FROM preference WHERE mono_coins <> 0;");
            migrationBuilder.Sql("UPDATE profile SET bank_balance = 0;");
            migrationBuilder.Sql("UPDATE preference SET mono_coins = 0;");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE profile SET bank_balance = (SELECT f.bank_balance FROM luam_frozen_balance f WHERE f.profile_id = profile.profile_id) WHERE profile_id IN (SELECT profile_id FROM luam_frozen_balance);");
            migrationBuilder.Sql("UPDATE preference SET mono_coins = (SELECT f.mono_coins FROM luam_frozen_savings f WHERE f.preference_id = preference.preference_id) WHERE preference_id IN (SELECT preference_id FROM luam_frozen_savings);");
            migrationBuilder.Sql("DROP TABLE luam_frozen_balance;");
            migrationBuilder.Sql("DROP TABLE luam_frozen_savings;");
        }
    }
}
