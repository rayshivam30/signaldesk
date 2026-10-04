using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SignalDesk.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddKnowledgeArticleChunks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "knowledge_article_chunks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uuid", nullable: false),
                    KnowledgeArticleId = table.Column<Guid>(type: "uuid", nullable: false),
                    ArticleVersion = table.Column<int>(type: "integer", nullable: false),
                    ChunkIndex = table.Column<int>(type: "integer", nullable: false),
                    Content = table.Column<string>(type: "text", nullable: false),
                    EmbeddingVector = table.Column<float[]>(type: "real[]", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_knowledge_article_chunks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_knowledge_article_chunks_knowledge_articles_KnowledgeArticleId",
                        column: x => x.KnowledgeArticleId,
                        principalTable: "knowledge_articles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_knowledge_article_chunks_OrganizationId_KnowledgeArticleId_ArticleVersion_ChunkIndex",
                table: "knowledge_article_chunks",
                columns: new[] { "OrganizationId", "KnowledgeArticleId", "ArticleVersion", "ChunkIndex" },
                unique: true);
            migrationBuilder.CreateIndex(
                name: "IX_knowledge_article_chunks_KnowledgeArticleId",
                table: "knowledge_article_chunks",
                column: "KnowledgeArticleId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable(name: "knowledge_article_chunks");
    }
}
