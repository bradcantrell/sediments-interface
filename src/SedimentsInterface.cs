// ──────────────────────────────────────────────────────────
// Sediments Interface — Geomorphology Table
// Reconstructed from realInterface.exe (IL + strings analysis)
// Namespace: realInterface  |  Assembly: dynamicGraphSample
// ──────────────────────────────────────────────────────────
// Dependencies:
//   MongoDB.Driver 2.2.4   — point cloud database
//   Microsoft.Kinect 2.0   — depth sensor input
//   OpenTK 1.1             — 3D rendering
//   OpenTK.GLControl       — OpenGL WinForms control
//   Rhino3dmIO 5.1         — Rhino geometry export
//   System.Windows.Forms   — UI framework
// ──────────────────────────────────────────────────────────

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Microsoft.Kinect;
using MongoDB.Bson;
using MongoDB.Driver;
using OpenTK;
using OpenTK.Graphics.OpenGL;

namespace realInterface
{
    // ═══════════════════════════════════════════════════════
    // DATABASE — MongoDB point cloud storage
    // ═══════════════════════════════════════════════════════
    public class Database
    {
        private MongoClient client;
        private IMongoDatabase database;
        private IMongoCollection<BsonDocument> depthCollection;
        private IMongoCollection<BsonDocument> namesCollection;
        private bool recording;
        private float depthFrameWidth;
        private string name;
        private string tag;
        private int frame;
        private double interval;
        private DateTime t;

        // ── Properties ──────────────────────────────────
        public bool Recording
        {
            get => recording;
            set => recording = value;
        }

        public string Name
        {
            get => name;
            set => name = value;
        }

        public string Tag
        {
            get => tag;
            set => tag = value;
        }

        // ── Constructor ─────────────────────────────────
        public Database()
        {
            // Connect to local MongoDB instance
            client = new MongoClient("mongodb://localhost:27017");
            database = client.GetDatabase("depthData");
            depthCollection = database.GetCollection<BsonDocument>("depthFrames");
            namesCollection = database.GetCollection<BsonDocument>("recordings");
            recording = false;
            frame = 0;
            interval = 0.0;
            t = DateTime.Now;
        }

        // ── Recording Control ───────────────────────────
        public void StartRecording()
        {
            recording = true;
            frame = 0;
            t = DateTime.Now;
            Console.WriteLine($"Recording started: {name}");
        }

        public void StopRecording()
        {
            recording = false;
            Console.WriteLine($"Recording stopped. Frames: {frame}");
        }

        // ── Frame Storage ───────────────────────────────
        public void AddPoint(Vector3 point, int frameIndex)
        {
            if (!recording) return;

            var doc = new BsonDocument
            {
                { "frame", frameIndex },
                { "x", point.X },
                { "y", point.Y },
                { "z", point.Z },
                { "timestamp", DateTime.Now },
                { "name", name ?? "" },
                { "tag", tag ?? "" }
            };
            depthCollection.InsertOne(doc);
        }

        public void InsertFrame(int frameIndex, CameraSpacePoint[] points)
        {
            if (!recording || points == null) return;

            var docs = new List<BsonDocument>();
            foreach (var pt in points)
            {
                docs.Add(new BsonDocument
                {
                    { "frame", frameIndex },
                    { "x", pt.X },
                    { "y", pt.Y },
                    { "z", pt.Z },
                    { "timestamp", DateTime.Now },
                    { "name", name ?? "" },
                    { "tag", tag ?? "" }
                });
            }

            if (docs.Count > 0)
            {
                depthCollection.InsertMany(docs);
                frame++;
            }
        }

        // ── Queries ─────────────────────────────────────
        public List<Vector3> GetFrame(int frameIndex)
        {
            var filter = Builders<BsonDocument>.Filter.Eq("frame", frameIndex);
            var docs = depthCollection.Find(filter).ToList();

            var points = new List<Vector3>();
            foreach (var doc in docs)
            {
                points.Add(new Vector3(
                    (float)doc["x"].AsDouble,
                    (float)doc["y"].AsDouble,
                    (float)doc["z"].AsDouble
                ));
            }
            return points;
        }

        public List<BsonDocument> GetRecordings()
        {
            return namesCollection.Find(new BsonDocument()).ToList();
        }

        public List<string> GetCollection()
        {
            var filter = new BsonDocument();
            var docs = depthCollection.Find(filter)
                .Project(Builders<BsonDocument>.Projection.Include("name"))
                .ToList();

            var names = new HashSet<string>();
            foreach (var doc in docs)
            {
                if (doc.Contains("name"))
                    names.Add(doc["name"].AsString);
            }
            return names.ToList();
        }

        public long FrameCount(string recordingName)
        {
            var filter = Builders<BsonDocument>.Filter.Eq("name", recordingName);
            return depthCollection.CountDocuments(filter);
        }

        public DeleteResult DeleteDocuments(string recordingName)
        {
            var filter = Builders<BsonDocument>.Filter.Eq("name", recordingName);
            return depthCollection.DeleteMany(filter);
        }
    }

    // ═══════════════════════════════════════════════════════
    // UI — Static helper
    // ═══════════════════════════════════════════════════════
    public class UI
    {
        public static float f = 1.0f;

        public UI()
        {
            f = 1.0f;
        }

        static UI()
        {
            f = 1.0f;
        }
    }

    // ═══════════════════════════════════════════════════════
    // PLAYBACK PANEL — WinForms timeline control
    // ═══════════════════════════════════════════════════════
    public class PlayBackPanel : Panel
    {
        public CheckBox Play;
        private Button Previous;
        private Button Next;
        public Button Export;
        public TrackBar frameSlider;
        public ComboBox recordings;
        private Label frameLabel;
        public TextBox filename;
        public Button Delete;
        private Timer timer;

        private Database db;
        private KinectSensor sensor;
        private DepthFrameReader depthFrameReader;
        private CoordinateMapper coordinateMapper;

        // Point cloud data
        private CameraSpacePoint[] cspoints;
        private Vector3[] depthPoints;
        private Vector3[] depthPointsPrev;
        private Vector3[] depthPointsSmooth;
        private ushort[] depthPixels;
        private byte[] depthFrameData;
        private int depthFrameDataSize;
        private FrameDescription depthFrameDescription;
        private int depthFrameWidth;
        private int depthFrameHeight;
        private object dframeLock = new object();
        private object capScreen = new object();
        private Bitmap bitmap;

        // Transform sliders
        private float clickedSliderZ;
        private float clickedTrX;
        private float clickedTrX2;
        private float clickedTrY;
        private float clickedTrY2;

        // OpenGL
        private GLControl glControl;

        // ── Constructor ─────────────────────────────────
        public PlayBackPanel()
        {
            InitializeComponent();
            db = new Database();
            InitializeKinect();
            InitializeOpenGL();
            LoadRecordings();
        }

        private void InitializeComponent()
        {
            Play = new CheckBox { Text = "Play", Location = new Point(10, 10) };
            Previous = new Button { Text = "◀◀", Location = new Point(60, 8), Size = new Size(30, 23) };
            Next = new Button { Text = "▶▶", Location = new Point(95, 8), Size = new Size(30, 23) };
            Export = new Button { Text = "Export", Location = new Point(130, 8), Size = new Size(55, 23) };
            Delete = new Button { Text = "Delete", Location = new Point(190, 8), Size = new Size(55, 23) };
            frameSlider = new TrackBar { Location = new Point(10, 38), Width = 400, Minimum = 0 };
            frameLabel = new Label { Location = new Point(420, 38), Text = "Frame: 0" };
            recordings = new ComboBox { Location = new Point(10, 60), Width = 200 };
            filename = new TextBox { Location = new Point(220, 60), Width = 150, Text = "recording_name" };
            timer = new Timer { Interval = 33 }; // ~30 FPS

            Play.CheckedChanged += Play_CheckedChanged;
            Previous.Click += (s, e) => { if (frameSlider.Value > 0) frameSlider.Value--; };
            Next.Click += (s, e) => { if (frameSlider.Value < frameSlider.Maximum) frameSlider.Value++; };
            Export.Click += Export_Click;
            Delete.Click += Delete_Click;
            frameSlider.ValueChanged += FrameSlider_ValueChanged;
            recordings.SelectedIndexChanged += Recordings_SelectedIndexChanged;
            timer.Tick += Timer_Tick;

            Controls.AddRange(new Control[] {
                Play, Previous, Next, Export, Delete,
                frameSlider, frameLabel, recordings, filename
            });
        }

        // ── Kinect Initialization ───────────────────────
        private void InitializeKinect()
        {
            sensor = KinectSensor.GetDefault();
            if (sensor == null) return;

            sensor.Open();
            depthFrameDescription = sensor.DepthFrameSource.FrameDescription;
            depthFrameWidth = depthFrameDescription.Width;
            depthFrameHeight = depthFrameDescription.Height;
            depthFrameDataSize = depthFrameWidth * depthFrameHeight;

            depthPixels = new ushort[depthFrameDataSize];
            depthFrameData = new byte[depthFrameDataSize * sizeof(ushort)];
            cspoints = new CameraSpacePoint[depthFrameDataSize];
            depthPoints = new Vector3[depthFrameDataSize];
            depthPointsPrev = new Vector3[depthFrameDataSize];
            depthPointsSmooth = new Vector3[depthFrameDataSize];

            coordinateMapper = sensor.CoordinateMapper;
            depthFrameReader = sensor.DepthFrameSource.OpenReader();
            depthFrameReader.FrameArrived += DepthFrameReader_FrameArrived;
        }

        // ── OpenGL Initialization ───────────────────────
        private void InitializeOpenGL()
        {
            glControl = new GLControl();
            glControl.Dock = DockStyle.Fill;
            glControl.Load += GlControl_Load;
            glControl.Paint += GlControl_Paint;
            glControl.Resize += GlControl_Resize;
            Controls.Add(glControl);
        }

        // ── Depth Frame Handler ─────────────────────────
        private void DepthFrameReader_FrameArrived(object sender, DepthFrameArrivedEventArgs e)
        {
            using (var frameRef = e.FrameReference)
            {
                var frame = frameRef.AcquireFrame();
                if (frame == null) return;

                lock (dframeLock)
                {
                    frame.CopyFrameDataToArray(depthPixels);

                    coordinateMapper.MapDepthFrameToCameraSpace(
                        depthPixels,
                        cspoints
                    );

                    // Convert to Vector3 and smooth
                    for (int i = 0; i < cspoints.Length; i++)
                    {
                        var pt = cspoints[i];
                        depthPoints[i] = new Vector3(pt.X, pt.Y, pt.Z);

                        // Simple exponential smoothing
                        depthPointsSmooth[i] = Vector3.Lerp(
                            depthPointsPrev[i],
                            depthPoints[i],
                            0.3f
                        );
                        depthPointsPrev[i] = depthPointsSmooth[i];
                    }

                    // Record frame if active
                    if (db.Recording)
                    {
                        db.InsertFrame(db.FrameCount(db.Name) > 0
                            ? (int)db.FrameCount(db.Name)
                            : 0,
                            cspoints);
                    }
                }
            }
        }

        // ── OpenGL Rendering ────────────────────────────
        private void GlControl_Load(object sender, EventArgs e)
        {
            GL.ClearColor(0.05f, 0.05f, 0.08f, 1.0f);
            GL.Enable(EnableCap.DepthTest);
            GL.Enable(EnableCap.Blend);
            GL.BlendFunc(BlendingFactorSrc.SrcAlpha, BlendingFactorDest.OneMinusSrcAlpha);
            GL.PointSize(2.0f);
        }

        private void GlControl_Resize(object sender, EventArgs e)
        {
            if (glControl.Width == 0 || glControl.Height == 0) return;
            GL.Viewport(0, 0, glControl.Width, glControl.Height);
        }

        private void GlControl_Paint(object sender, PaintEventArgs e)
        {
            Render();
        }

        public void Render()
        {
            if (glControl == null) return;

            glControl.MakeCurrent();

            GL.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);
            GL.MatrixMode(MatrixMode.Projection);
            GL.LoadIdentity();
            Matrix4 proj = Matrix4.CreatePerspectiveFieldOfView(
                MathHelper.DegreesToRadians(60.0f),
                (float)glControl.Width / glControl.Height,
                0.1f, 100.0f);
            GL.LoadMatrix(ref proj);

            GL.MatrixMode(MatrixMode.Modelview);
            GL.LoadIdentity();

            // Camera transform — orbit around point cloud
            Matrix4 view = Matrix4.LookAt(
                new Vector3(clickedTrX, clickedTrY, clickedSliderZ),
                new Vector3(0, 0, 0),
                new Vector3(0, 1, 0));
            GL.LoadMatrix(ref view);

            // Render point cloud
            GL.Begin(PrimitiveType.Points);
            lock (dframeLock)
            {
                var points = depthPointsSmooth;
                for (int i = 0; i < points.Length; i += 2) // skip every other point for performance
                {
                    var pt = points[i];
                    if (pt.Z > 0 && pt.Z < 8.0f) // valid depth range
                    {
                        // Color by depth
                        float depth = pt.Z / 8.0f;
                        GL.Color3(0.2f + depth * 0.8f, 0.4f - depth * 0.3f, 1.0f - depth);
                        GL.Vertex3(pt.X, pt.Y, -pt.Z);
                    }
                }
            }
            GL.End();

            glControl.SwapBuffers();
        }

        // ── Event Handlers ──────────────────────────────
        private void Play_CheckedChanged(object sender, EventArgs e)
        {
            if (Play.Checked)
                timer.Start();
            else
                timer.Stop();
        }

        private void Timer_Tick(object sender, EventArgs e)
        {
            if (db.Recording)
            {
                // In playback mode, advance through recorded frames
                frameSlider.Maximum = (int)db.FrameCount(recordings.Text);
            }
            Render();
        }

        private void FrameSlider_ValueChanged(object sender, EventArgs e)
        {
            frameLabel.Text = $"Frame: {frameSlider.Value}";
            Render();
        }

        private void Recordings_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (recordings.SelectedItem == null) return;
            var name = recordings.SelectedItem.ToString();
            frameSlider.Maximum = (int)db.FrameCount(name);
            frameSlider.Value = 0;
            filename.Text = name;
        }

        private void LoadRecordings()
        {
            var recs = db.GetRecordings();
            recordings.Items.Clear();
            foreach (var rec in recs)
            {
                if (rec.Contains("name"))
                    recordings.Items.Add(rec["name"].AsString);
            }
        }

        private void Export_Click(object sender, EventArgs e)
        {
            // Export current recording as Rhino-compatible mesh
            var name = filename.Text;
            var points = db.GetFrame(frameSlider.Value);

            // Write point cloud to file
            using (var writer = new System.IO.StreamWriter($"{name}_frame{frameSlider.Value}.txt"))
            {
                foreach (var pt in points)
                {
                    writer.WriteLine($"{pt.X},{pt.Y},{pt.Z}");
                }
            }

            MessageBox.Show($"Exported {points.Count} points to {name}_frame{frameSlider.Value}.txt");
        }

        private void Delete_Click(object sender, EventArgs e)
        {
            var name = filename.Text;
            var result = MessageBox.Show($"Delete recording '{name}'?", "Confirm",
                MessageBoxButtons.YesNo);

            if (result == DialogResult.Yes)
            {
                db.DeleteDocuments(name);
                LoadRecordings();
            }
        }
    }
}
