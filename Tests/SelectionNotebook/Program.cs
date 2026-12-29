using System;
using System.Collections.Generic;
using MixMaster.Core;

public static class Program
{
    private static int assertions;
    private static void Check(bool condition, string message)
    { assertions++; if (!condition) throw new Exception(message); }

    public static int Run()
    {
        var source = new List<string>();
        var ids = new List<string>();
        for (int count=0; count<=5000; count++)
        {
            SelectionNotebookHistory.Capture(source, s=>s, ids);
            Check(ids.Count==Math.Min(count,30),"bounded count");
            for(int i=0;i<ids.Count;i++)
                Check(ids[i]=="id"+(count-1-i),"exact newest-first order");
            Check(SelectionNotebookHistory.PageCount(ids.Count)==Math.Max(1,(ids.Count+4)/5),"page count");
            source.Add("id"+count);
        }
        // This represents reopening after the ordered owned list is reloaded.
        var restored = new List<string>(source);
        SelectionNotebookHistory.Capture(restored, s=>s, ids);
        Check(ids[0]=="id5000" && ids[29]=="id4971","same saved order");
        // While the note is open, new arrivals and removals cannot move the
        // current snapshot. Details resolve an exact retained ID, not a row index.
        var selected = ids[7];
        restored.Add("new");
        restored.Remove(selected);
        Check(ids[7]==selected && !restored.Contains(ids[7]),"removed selected id cannot be redirected");
        SelectionNotebookHistory.Capture(restored,s=>s,ids);
        Check(ids[0]=="new" && !ids.Contains(selected),"explicit refresh excludes removed individual");
        SelectionNotebookHistory.Capture(new[]{"a",null,"b","a",""}, s=>s, ids);
        Check(ids.Count==2 && ids[0]=="a" && ids[1]=="b","ignore malformed/duplicate entries");
        SelectionNotebookHistory.Capture<string>(null,s=>s,ids);
        Check(ids.Count==0,"missing data");
        return assertions;
    }

    public static void Main() => Console.WriteLine(Run()+" notebook history assertions passed");
}
