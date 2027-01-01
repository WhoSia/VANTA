using System.Diagnostics;
using Vanta.Core;

// Measurement modes. Each call verifies an existing staged output with one tier.
internal static class FastVerificationBench
{
    internal static async Task TimeAsync(string ffmpeg,string ffprobe,string source,string staged,VerificationTier tier,int reps,CancellationToken ct)
    {
        for(int rep=0;rep<reps;rep++)
        {
            var clock=Stopwatch.StartNew();
            await FastVerificationScreen.VerifyStagedAsync(ffmpeg,ffprobe,source,staged,tier,ct);
            Console.WriteLine(FormattableString.Invariant($"VERIFY_BENCH tier={tier} rep={rep} seconds={clock.Elapsed.TotalSeconds:F3}"));
        }
    }

    // Single-byte corruption at seeded offsets in the middle 80% of the file. Size and
    // container structure are kept where possible; each tier is asked to reject it.
    internal static async Task InjectAsync(string ffmpeg,string ffprobe,string source,string staged,int count,int seed,string scratch,CancellationToken ct)
    {
        var rng=new Random(seed);
        long length=new FileInfo(staged).Length;
        var tally=Enum.GetValues<VerificationTier>().ToDictionary(t=>t,_=>0);
        for(int i=0;i<count;i++)
        {
            string copy=Path.Combine(scratch,$"inject-{i}.mp4");
            File.Copy(staged,copy,true);
            long offset=(long)(length*(0.1+0.8*rng.NextDouble()));
            using(var f=new FileStream(copy,FileMode.Open,FileAccess.ReadWrite))
            {
                f.Position=offset;int b=f.ReadByte();f.Position=offset;f.WriteByte((byte)(b^0xFF));
            }
            foreach(var tier in tally.Keys.ToArray())
            {
                string message="accepted";
                try{await FastVerificationScreen.VerifyStagedAsync(ffmpeg,ffprobe,source,copy,tier,ct);}
                catch(Exception ex) when(ex is not OperationCanceledException){message=ex.GetType().Name;tally[tier]++;}
                Console.WriteLine(FormattableString.Invariant($"VERIFY_INJECT tier={tier} offset={offset} size={length} result={message}"));
            }
            File.Delete(copy);
        }
        foreach(var t in tally)Console.WriteLine(FormattableString.Invariant($"VERIFY_INJECT_SUMMARY tier={t.Key} detected={t.Value}/{count}"));
    }
}
