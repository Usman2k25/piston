using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Piston.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddKnowledgeSource : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_KnowledgeDocuments_OwnerId",
                table: "KnowledgeDocuments");

            migrationBuilder.AddColumn<Guid>(
                name: "SourceId",
                table: "KnowledgeDocuments",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_KnowledgeDocuments_OwnerId_SourceId",
                table: "KnowledgeDocuments",
                columns: new[] { "OwnerId", "SourceId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_KnowledgeDocuments_OwnerId_SourceId",
                table: "KnowledgeDocuments");

            migrationBuilder.DropColumn(
                name: "SourceId",
                table: "KnowledgeDocuments");

            migrationBuilder.CreateIndex(
                name: "IX_KnowledgeDocuments_OwnerId",
                table: "KnowledgeDocuments",
                column: "OwnerId");
        }
    }
}
