#if UNITY_EDITOR
using System.Runtime.CompilerServices;

// テストと、開発用の道具（録画・写真・使いやすさテストの受け口）から、中の型を使えるようにする。
// どちらもこのリポジトリの中だけにあり、配布するパッケージには入らない
[assembly: InternalsVisibleTo("TokageWorks.CableGenerator.Editor.Tests")]
[assembly: InternalsVisibleTo("TokageWorks.CableGenerator.Demo.Editor")]
#endif
