using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Platform.Persistence.Migrations;

/// <summary>
/// B1 M7 t1 (client decisions 2026-12-21): (1) DRAFT Arabic and English descriptions for the 16 catalog services
/// (API-86 / P3M6-9; text in <c>docs/content/catalog-descriptions-draft.md</c>, awaiting the client's approval). Only rows
/// whose description is still empty are filled, so an admin's edits are never overwritten.
/// (2) B1-11: consent records have no deletion date. Even if someone adds a retention policy for them, the DELETE
/// trigger now refuses unconditionally (the retention exception of <c>tg_append_only</c> no longer applies to consents).
/// </summary>
[DbContext(typeof(AppDbContext))]
[Migration("20261221010000_CatalogDescriptionsDraft")]
public sealed class CatalogDescriptionsDraft : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql("""
            UPDATE app.catalog_services c
            SET description_en = COALESCE(c.description_en, v.en), description_ar = COALESCE(c.description_ar, v.ar)
            FROM (VALUES
             ('D-01', 'A complete interior design: concept, furniture layouts and 3D images of your spaces.', 'تصميم داخلي متكامل يشمل الفكرة العامة ومخططات توزيع الأثاث وصورًا ثلاثية الأبعاد لمساحاتك.'),
             ('D-02', 'Planning how to use each space: room sizes, circulation and furniture placement, as plans only.', 'تخطيط استخدام كل مساحة: أحجام الغرف والحركة داخل المكان وتوزيع الأثاث، على شكل مخططات فقط.'),
             ('D-03', 'Realistic 3D images of a design so you can see the result before work starts.', 'صور ثلاثية الأبعاد واقعية للتصميم لتتمكن من رؤية النتيجة قبل بدء التنفيذ.'),
             ('D-04', 'A visit to your site or a consultation session with advice on layout, materials and colours.', 'زيارة لموقعك أو جلسة استشارية تتضمن نصائح حول التوزيع والمواد والألوان.'),
             ('D-05', 'Choosing furniture, fabrics, accessories and décor that match your style and budget.', 'اختيار الأثاث والأقمشة والإكسسوارات والديكور بما يناسب ذوقك وميزانيتك.'),
             ('D-06', 'Kitchen design: layout, cabinets, surfaces, appliances and finishes.', 'تصميم المطبخ: التوزيع والخزائن والأسطح والأجهزة والتشطيبات.'),
             ('D-07', 'Lighting design: where and which lights to use for comfort, mood and energy saving.', 'تصميم الإضاءة: مواقع الإنارة وأنواعها لتحقيق الراحة والأجواء المناسبة وتوفير الطاقة.'),
             ('D-08', 'Design of gardens, terraces and other outdoor areas of your property.', 'تصميم الحدائق والتراسات والمساحات الخارجية الأخرى في عقارك.'),
             ('I-01', 'Turnkey fit-out of the whole property by one freelancer, from finishing works to handing over the keys.', 'تشطيب كامل للعقار على يد مستقل واحد، من أعمال التشطيب حتى تسليم المفتاح.'),
             ('I-02', 'Gypsum board walls, false ceilings and decorative ceiling works.', 'أعمال الجبس بورد والأسقف المستعارة والأسقف الديكورية.'),
             ('I-03', 'Painting, plaster and decorative wall finishes.', 'أعمال الدهانات والمعجون والتشطيبات الديكورية للجدران.'),
             ('I-04', 'Supply and installation of flooring such as tiles, marble, parquet or vinyl.', 'توريد وتركيب الأرضيات مثل البلاط والرخام والباركيه والفينيل.'),
             ('I-05', 'Making and installing built-in units, wardrobes, doors and other woodwork.', 'تصنيع وتركيب الوحدات المدمجة والخزائن والأبواب وسائر أعمال النجارة.'),
             ('I-06', 'Supply and installation of the kitchen: cabinets, surfaces and connections.', 'توريد وتركيب المطبخ: الخزائن والأسطح ووصلات الخدمات.'),
             ('I-07', 'Delivery, assembly and arrangement of furniture in your property.', 'توصيل الأثاث وتركيبه وترتيبه في عقارك.'),
             ('I-08', 'Installing lighting fixtures, switches, sockets and finishing the electrical work.', 'تركيب وحدات الإضاءة والمفاتيح والمقابس وإنهاء الأعمال الكهربائية.')
            ) AS v(code, en, ar)
            WHERE c.code = v.code AND (c.description_en IS NULL OR c.description_ar IS NULL);

            CREATE FUNCTION app.tg_consents_never_delete() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                RAISE EXCEPTION 'app.consents has no deletion date: DELETE is never allowed' USING ERRCODE = '42501';
            END $$;
            DROP TRIGGER trg_consents_append_only ON app.consents;
            CREATE TRIGGER trg_consents_append_only BEFORE DELETE ON app.consents
                FOR EACH ROW EXECUTE FUNCTION app.tg_consents_never_delete();
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql("""
            DROP TRIGGER trg_consents_append_only ON app.consents;
            CREATE TRIGGER trg_consents_append_only BEFORE DELETE ON app.consents
                FOR EACH ROW EXECUTE FUNCTION app.tg_append_only('accepted_at', 'CONSENTS');
            DROP FUNCTION app.tg_consents_never_delete();
            """);
    }
}
