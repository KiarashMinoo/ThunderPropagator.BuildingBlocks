using ThunderPropagator.BuildingBlocks.Application;

namespace ThunderPropagator.UnitTests.BuildingBlocks.Applications
{
    public
#if !DEBUG
        sealed
#endif
        class ConcurrentStringBuilderConcurrencyTests
    {
        // Parallel.For does not run its iterations in order, so these tests never assert the order of
        // the appended numbers. They assert what is deterministic: no append is lost or duplicated
        // (the same multiset of characters as 0..99 appended once each) and the resulting length.
        private static readonly string ExpectedCharacters = SortedCharacters(string.Concat(Enumerable.Range(0, 100)));

        private static string SortedCharacters(string value)
        {
            return new string(value.OrderBy(c => c).ToArray());
        }

        [Fact]
        public void ConcurrentAppend_CorrectResult()
        {
            // Arrange
            var concurrentStringBuilder = new ConcurrentStringBuilder();

            // Act
            Parallel.For(0, 100, i => { concurrentStringBuilder.Append(i.ToString()); });

            // Assert
            Assert.Equal(ExpectedCharacters, SortedCharacters(concurrentStringBuilder.ToString()));
        }

        [Fact]
        public void ConcurrentAppendWithConcurrentRead_CorrectResult()
        {
            // Arrange
            var concurrentStringBuilder = new ConcurrentStringBuilder();
            using var appendsDone = new ManualResetEventSlim(false);

            // Act
            Parallel.Invoke(
                () =>
                {
                    Parallel.For(0, 100, i => { concurrentStringBuilder.Append(i.ToString()); });
                    appendsDone.Set();
                },
                () =>
                {
                    // Read while the appends run, then again once they are all done.
                    Assert.NotNull(concurrentStringBuilder.ToString());

                    Assert.True(appendsDone.Wait(TimeSpan.FromSeconds(30)), "Appends did not finish in time");
                    Assert.Equal(ExpectedCharacters, SortedCharacters(concurrentStringBuilder.ToString()));
                });

            // Additional Assert (Ensure the append is correct)
            Assert.Equal(ExpectedCharacters, SortedCharacters(concurrentStringBuilder.ToString()));
        }

        [Fact]
        public void ConcurrentAppendWithConcurrentRemove_CorrectResult()
        {
            // Arrange
            var concurrentStringBuilder = new ConcurrentStringBuilder();
            using var appendsDone = new ManualResetEventSlim(false);

            // Act
            Parallel.Invoke(
                () =>
                {
                    Parallel.For(0, 100, i => { concurrentStringBuilder.Append(i.ToString()); });
                    appendsDone.Set();
                },
                () =>
                {
                    Assert.True(appendsDone.Wait(TimeSpan.FromSeconds(30)), "Appends did not finish in time");

                    // Remove a portion of the StringBuilder once all appends are in
                    concurrentStringBuilder.Remove(10, 90);
                });

            // Assert - 0..99 append 190 characters in total, and 90 of them were removed
            Assert.Equal(100, concurrentStringBuilder.ToString().Length);
        }
    }
}
