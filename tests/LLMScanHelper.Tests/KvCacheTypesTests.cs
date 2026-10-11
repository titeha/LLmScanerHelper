using LlmScanHelper.Models.Kv;

using Xunit;

namespace LlmScanHelper.Tests
{
    /// <summary>
    /// Тесты для KvCacheTypes: каталог ровно из 9 значений help (-ctk/-ctv), байты на элемент
    /// вычисляются из GgmlTypes (type_size / blck_size) и совпадают с ожидаемыми числами.
    /// </summary>
    public class KvCacheTypesTests
    {
        [Fact]
        public void Allowed_ContainsNineValuesInHelpOrder()
        {
            var expected = new[]
            {
                "f32", "f16", "bf16", "q8_0", "q4_0", "q4_1", "iq4_nl", "q5_0", "q5_1",
            };

            Assert.Equal(expected, KvCacheTypes.Allowed);
        }

        [Theory]
        [InlineData("f32")]
        [InlineData("f16")]
        [InlineData("bf16")]
        [InlineData("q8_0")]
        [InlineData("q4_0")]
        [InlineData("q4_1")]
        [InlineData("iq4_nl")]
        [InlineData("q5_0")]
        [InlineData("q5_1")]
        public void IsAllowed_KnownTypes_True(string value)
        {
            Assert.True(KvCacheTypes.IsAllowed(value));
        }

        [Theory]
        [InlineData("F16")]      // регистронезависимо
        [InlineData("Q8_0")]
        [InlineData(" Q8_0 ")]   // ведущие/хвостовые пробелы нормализуются trim'ом
        [InlineData("f16")]
        public void IsAllowed_CaseInsensitiveAndTrimmed_True(string value)
        {
            Assert.True(KvCacheTypes.IsAllowed(value));
        }

        [Theory]
        [InlineData("q9_9")]
        [InlineData("")]
        [InlineData(null)]
        public void IsAllowed_UnknownOrEmpty_False(string? value)
        {
            Assert.False(KvCacheTypes.IsAllowed(value));
        }

        [Theory]
        [InlineData("f32",     4.0)]
        [InlineData("f16",     2.0)]
        [InlineData("bf16",    2.0)]
        [InlineData("q8_0",    1.0625)]
        [InlineData("q4_0",    0.5625)]
        [InlineData("q4_1",    0.625)]
        [InlineData("iq4_nl",  0.5625)]
        [InlineData("q5_0",    0.6875)]
        [InlineData("q5_1",    0.75)]
        public void TryGetBytesPerElement_KnownTypes_Exact(string value, double expected)
        {
            Assert.True(KvCacheTypes.TryGetBytesPerElement(value, out var bytes));
            Assert.Equal(expected, bytes, 9); // точность 1e-9
        }

        [Fact]
        public void BytesPerElement_AreMonotonic()
        {
            double BytesOf(string name) =>
                KvCacheTypes.TryGetBytesPerElement(name, out var bytes) ? bytes : double.NaN;

            double f32 = BytesOf("f32");
            double f16 = BytesOf("f16");
            double bf16 = BytesOf("bf16");
            double q8_0 = BytesOf("q8_0");
            double q5_1 = BytesOf("q5_1");
            double q5_0 = BytesOf("q5_0");
            double q4_1 = BytesOf("q4_1");
            double q4_0 = BytesOf("q4_0");
            double iq4_nl = BytesOf("iq4_nl");

            Assert.True(f32 > f16);
            Assert.Equal(f16, bf16);
            Assert.True(f16 > q8_0);
            Assert.True(q8_0 > q5_1);
            Assert.True(q5_1 > q5_0);
            Assert.True(q5_0 > q4_1);
            Assert.True(q4_1 > q4_0);
            Assert.Equal(q4_0, iq4_nl);
        }

        [Theory]
        [InlineData("q9_9")]
        [InlineData("")]
        [InlineData(null)]
        public void UnknownType_NotAllowed_NoExactBytes_Approximate_DefaultIsF16(string? value)
        {
            Assert.False(KvCacheTypes.IsAllowed(value));
            Assert.False(KvCacheTypes.TryGetBytesPerElement(value, out _));
            Assert.True(KvCacheTypes.IsApproximate(value));

            // Дефолт для неизвестного типа — значение f16 (2.0), помеченное как приближение.
            Assert.Equal(2.0, KvCacheTypes.BytesPerElementOrDefault(value), 9);
        }

        [Fact]
        public void KnownType_IsNotApproximate()
        {
            Assert.False(KvCacheTypes.IsApproximate("f16"));
            Assert.False(KvCacheTypes.IsApproximate("q8_0"));
        }
    }
}
