// Call on a background MTA thread after verifying the Codex package and HWND.
// Returns one snapshot. The caller must revalidate foreground, responsiveness,
// and consecutive stable probe results before handing off. No text properties,
// editor values, titles, or user actions are requested.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Automation;

internal static class FadeReady {
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);

    static bool Usable(IntPtr hwnd) {
        return hwnd!=IntPtr.Zero && IsWindowVisible(hwnd) && !IsIconic(hwnd) && IsWindowEnabled(hwnd);
    }

    static bool Has(AutomationElement node,AutomationProperty key,bool expected) {
        object result=node.GetCachedPropertyValue(key,true);
        return result is bool && (bool)result==expected;
    }

    // One batched, structural read. Restrict element types to avoid fetching
    // the contents of messages, and exclude the native window caption buttons.
    static AutomationElementCollection Controls(AutomationElement root) {
        var cache=new CacheRequest();
        cache.AutomationElementMode=AutomationElementMode.None;
        cache.Add(AutomationElement.ControlTypeProperty);
        cache.Add(AutomationElement.BoundingRectangleProperty);
        cache.Add(AutomationElement.IsOffscreenProperty);
        cache.Add(AutomationElement.IsEnabledProperty);
        cache.Add(AutomationElement.IsKeyboardFocusableProperty);
        cache.Add(AutomationElement.IsPasswordProperty);
        cache.Add(AutomationElement.IsTextPatternAvailableProperty);
        cache.Add(AutomationElement.IsValuePatternAvailableProperty);
        cache.Add(ValuePattern.IsReadOnlyProperty);
        var types=new[] {ControlType.Group,ControlType.Document,ControlType.Edit,ControlType.Button};
        var clauses=Array.ConvertAll(types,t=>(Condition)new PropertyCondition(AutomationElement.ControlTypeProperty,t));
        using(cache.Activate()) {
            return root.FindAll(TreeScope.Descendants,new OrCondition(clauses));
        }
    }

    public static bool Probe(IntPtr hwnd,out int sidebarPx,out string reason, out System.Windows.Rect editor,out System.Windows.Rect button) {
        editor=button=System.Windows.Rect.Empty;
        sidebarPx=0;
        reason="window-unavailable";
        if(!Usable(hwnd)) return false;
        try {
            var root=AutomationElement.FromHandle(hwnd);
            var area=root.Current.BoundingRectangle;
            if (area.IsEmpty || area.Width<300 || area.Height<200) return false;
            double w=area.Width,h=area.Height;
            var items=Controls(root);
            bool document=false;
            var edits=new List<System.Windows.Rect>();
            var buttons=new List<System.Windows.Rect>();
            var groups=new List<System.Windows.Rect>();
            foreach(AutomationElement e in items) {
                var a=e.Cached;
                if(!a.IsEnabled || a.IsOffscreen) continue;
                var rect=a.BoundingRectangle;
                if(rect.IsEmpty || rect.Width<5 || rect.Height<5) continue;
                rect.Intersect(area);
                if(rect.IsEmpty || rect.Width<5 || rect.Height<5) continue;
                rect.Offset(-area.Left,-area.Top);
                var type=a.ControlType;
                if(type==ControlType.Document && rect.Width>=.7*w && rect.Height>=.64*h) {
                    document=true;
                } else if(type==ControlType.Group && rect.Height>=h*.56) {
                    groups.Add(rect);
                } else if(type==ControlType.Button && a.IsKeyboardFocusable && rect.Top>h*.06) {
                    buttons.Add(rect);
                } else if(type==ControlType.Edit && a.IsKeyboardFocusable &&
                    rect.Width>=Math.Min(.25*w,164) && rect.Height>=12 && rect.Top>=h*.21 &&
                    Has(e,AutomationElement.IsPasswordProperty,false) &&
                    Has(e,AutomationElement.IsTextPatternAvailableProperty,true) &&
                    Has(e,AutomationElement.IsValuePatternAvailableProperty,true) &&
                    Has(e,ValuePattern.IsReadOnlyProperty,false)) {
                    edits.Add(rect);
                }
            }
            if(!document) { reason="document-pending"; return false; }
            // Pick a full-height left section with a matching adjacent region.
            // A collapsed sidebar has no such pair and intentionally returns 0.
            double best=0;
            foreach(var left in groups) {
                if(left.Left>8 || left.Width<100 || left.Width>w*.55) continue;
                foreach(var right in groups) {
                    if(Math.Abs(left.Right-right.Left)>4 || right.Width<w*.28) continue;
                    double score=left.Height+right.Height+right.Width;
                    if(score>best) { best=score; sidebarPx=(int)Math.Round(left.Right); }
                }
            }
            if(edits.Count==0) {reason="composer-pending";return false;}
            foreach(var edit in edits) {
                if(edit.Left<sidebarPx-3 || edit.Bottom>h+1)continue;
                int count=0;
                foreach(var b in buttons) {
                    double cx=b.Left+b.Width*.5,cy=b.Top+b.Height*.5;
                    if(cx<edit.Left-48 || cx>edit.Right+80 || cy<edit.Top-4 || cy>edit.Bottom+Math.Max(84,h*.09)) continue;
                    count++;
                }
                if(count<2)continue;
                if(!Usable(hwnd) || root.Current.BoundingRectangle!=area) {reason="window-changed";return false;}
                editor=edit;
                foreach(var b in buttons){
                    if(b.Left>=0 && b.Right<=sidebarPx+1 && b.Width>=26 && b.Height>=14 &&
                       b.Top>=32 && b.Top<h*.25 && (button.IsEmpty || b.Top<button.Top))button=b;
                }
                reason="document-and-composer";
                return true;
            }
            reason="actions-pending";
            return false;
        } catch(Exception) {
            // A renderer reload, denied UIA access or a stale element must not
            // become a readiness signal. The next probe gets a fresh root.
            sidebarPx=0;
            reason="uia-unavailable";return false;
        }
    }
}
