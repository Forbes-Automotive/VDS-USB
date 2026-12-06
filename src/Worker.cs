// VDS-USB - one background thread owns the K-line. The UI queues jobs; while idle the thread
// keeps the session alive with ACK blocks (KW1281 drops the link after ~1.1 s of silence).
using System;
using System.Collections.Generic;
using System.Threading;

namespace VdsUsb
{
    class Worker
    {
        readonly Thread thread;
        readonly object lk = new object();
        readonly Queue<Action> queue = new Queue<Action>();
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        volatile bool quit;
        Action loopJob;

        public volatile bool Cancel;          // long jobs poll this
        public Kw1281 Session;                // touched only on the worker thread
        public Config Cfg;

        public Action<string> OnInfo;         // called on the worker thread
        public Action<string> OnError;
        public Action OnLinkLost;
        public Action<bool> OnBusy;

        public Worker(Config cfg)
        {
            Cfg = cfg;
            thread = new Thread(Run);
            thread.IsBackground = true;
            thread.Name = "K-line";
            thread.Start();
        }

        public void Post(Action job)
        {
            lock (lk) queue.Enqueue(job);
            wake.Set();
        }

        public void StartLoop(Action job)
        {
            lock (lk) { loopJob = job; Cancel = false; }
            wake.Set();
        }

        public void StopLoop()
        {
            lock (lk) loopJob = null;
            Cancel = true;
            wake.Set();
        }

        public bool Looping { get { lock (lk) return loopJob != null; } }

        public void Quit()
        {
            quit = true;
            Cancel = true;
            wake.Set();
            thread.Join(3000);
        }

        void Run()
        {
            while (!quit)
            {
                Action job = null;
                bool fromLoop = false;
                lock (lk)
                {
                    if (queue.Count > 0) job = queue.Dequeue();
                    else if (loopJob != null) { job = loopJob; fromLoop = true; }
                }
                if (job != null)
                {
                    if (!fromLoop) { Cancel = false; if (OnBusy != null) OnBusy(true); }
                    try { job(); }
                    catch (KLineException ex) { LinkLost(ex.Message); }
                    catch (System.IO.IOException ex) { LinkLost(ex.Message); }
                    catch (UnauthorizedAccessException ex) { LinkLost(ex.Message); }
                    catch (Exception ex) { if (OnError != null) OnError(ex.ToString()); lock (lk) loopJob = null; }
                    finally { if (!fromLoop && OnBusy != null) OnBusy(false); }
                    continue;
                }

                if (Session != null && Session.Connected)
                {
                    if (wake.WaitOne(Math.Max(50, Cfg.t_rb_idle_usec / 1000))) continue;   // new job arrived
                    try { Session.KeepAlive(); }
                    catch (KLineException ex) { LinkLost(ex.Message); }
                    catch (System.IO.IOException ex) { LinkLost(ex.Message); }
                }
                else wake.WaitOne(500);
            }
            try { if (Session != null) { Session.End(); Session.Io.Dispose(); } } catch (Exception) { }
        }

        void LinkLost(string why)
        {
            lock (lk) loopJob = null;
            if (Session != null) Session.Connected = false;
            if (OnError != null) OnError("Contact break: " + why);
            if (OnLinkLost != null) OnLinkLost();
        }
    }
}
