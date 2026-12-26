using Xunit;

// 所有测试共享静态的 AppPaths / AppServices（运行时基准目录），因此必须串行执行。
[assembly: CollectionBehavior(DisableTestParallelization = true)]
