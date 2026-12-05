using NUnit.Framework;
using System;

namespace UnitTestPTZPadController
{
    public class TestProjectUnitTest
    {
        [Test]
        public void TestsUseTheSystemReactiveOfTheApplication()
        {
            // MainWindow uses ObserveOnDispatcher: only in the WPF build of System.Reactive (UseWPF in the test project).
            Assert.IsNotNull(Type.GetType("System.Reactive.Linq.DispatcherObservable, System.Reactive"));
        }
    }
}
