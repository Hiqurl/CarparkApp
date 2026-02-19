using System;
using System.Collections.Generic;
using System.Configuration;
using System.Data.SqlClient;
using System.Windows.Forms;
using System.Data;
using System.Windows.Forms.DataVisualization.Charting;


namespace CaarparkApp
{
   

    public partial class Form1 : Form
    {
        private bool _lastWasIn = true; // remembers whether to show enter/exit image

        // Prevent unnecessary UI redraw
        private string _lastLot67Ui = "";
        private DataComms dataComms;

        // Prevent repeated Lot 67 log spam
        private string _lastLot67Shown = "";

        // Debounce repeated RFID scans
        private string _lastRfid = "";
        private DateTime _lastRfidTime = DateTime.MinValue;

        // Read connection string from App.config
        private readonly string _connStr =
            ConfigurationManager.ConnectionStrings["DataCommsDBConnection"].ConnectionString;

        // ✅ NEW database table
        private const string USERS_TABLE = "MyUser";

        // Cache RFID -> Name
        private Dictionary<string, string> _rfidCache =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public Form1()
        {
            InitializeComponent();
        }

        private void Form1_Load(object sender, EventArgs e)
        {
            InitComms();
            DbSmokeTest();
            SetupChart();
            LoadEntriesPerHourToday();
            pnlTotalCars.BackColor = System.Drawing.Color.FromArgb(45, 62, 80);
            lblTotalCars.ForeColor = System.Drawing.Color.White;
            lblTotalTitle.ForeColor = System.Drawing.Color.White;


        }

        private void InitComms()
        {
            dataComms = new DataComms();
            dataComms.dataReceiveEvent += new DataComms.DataReceivedDelegate(CommsDataReceived);
        }

        // RFID -> Name (DB)
        private string GetNameFromRfid(string rfid)
        {
            if (string.IsNullOrWhiteSpace(rfid))
                return null;

            string name;
            if (_rfidCache.TryGetValue(rfid, out name))
                return name;

            // ✅ NEW DB column: UniqueRFID (hex string)
            string sql = "SELECT TOP 1 [Name] FROM [" + USERS_TABLE + "] WHERE [UniqueRFID] = @rfid";

            using (SqlConnection conn = new SqlConnection(_connStr))
            using (SqlCommand cmd = new SqlCommand(sql, conn))
            {
                cmd.Parameters.AddWithValue("@rfid", rfid);
                conn.Open();

                object result = cmd.ExecuteScalar();
                name = (result == null) ? null : result.ToString();

                if (!string.IsNullOrEmpty(name))
                    _rfidCache[rfid] = name;

                return name;
            }
        }

        private void DbSmokeTest()
        {
            try
            {
                using (SqlConnection conn = new SqlConnection(_connStr))
                using (SqlCommand cmd = new SqlCommand("SELECT DB_NAME()", conn))
                {
                    conn.Open();
                    string dbName = Convert.ToString(cmd.ExecuteScalar());

                    listBox1.Items.Add(DateTime.Now.ToString("HH:mm:ss") + " DB connected OK. DB=" + dbName);
                    listBox1.TopIndex = listBox1.Items.Count - 1;
                }
            }
            catch (Exception ex)
            {
                listBox1.Items.Add(DateTime.Now.ToString("HH:mm:ss") + " DB CONNECT FAIL: " + ex.Message);
                listBox1.TopIndex = listBox1.Items.Count - 1;
            }
        }


        // Data from Raspberry Pi
        public void CommsDataReceived(string data)
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action<string>(CommsDataReceived), data);
                return;
            }

            if (string.IsNullOrWhiteSpace(data))
                return;

            // Expect KEY=VALUE
            string[] parts = data.Split(new[] { '=' }, 2);
            if (parts.Length != 2) return;

            string key = parts[0].Trim();
            string value = parts[1].Trim();

            // ================================
            // TOTAL CARS (Pi controls this)
            // ================================
            if (key.Equals("CARS", StringComparison.OrdinalIgnoreCase))
            {
                lblTotalCars.Text = value;
                return;
            }

            // ================================
            // LOT 67 STATUS (textbox + graphic + log)
            // ================================
            if (key.Equals("LOT67", StringComparison.OrdinalIgnoreCase))
            {
                

                // update visual card
                UpdateLot67Graphic(value);

                // log only when changed
                if (!value.Equals(_lastLot67Shown, StringComparison.OrdinalIgnoreCase))
                {
                    listBox1.Items.Add(
                        DateTime.Now.ToString("HH:mm:ss") + " Lot 67 is " + value);
                    listBox1.TopIndex = listBox1.Items.Count - 1;
                    _lastLot67Shown = value;
                }
                return;
            }

            // ================================
            // IN / OUT EVENTS FROM PI
            // Format: RFID|yyyy-MM-dd HH:mm:ss
            // ================================
            if (key.Equals("IN", StringComparison.OrdinalIgnoreCase) ||
                key.Equals("OUT", StringComparison.OrdinalIgnoreCase))
            {
                string rfid = value;
                string timeStr = "";
                DateTime eventTime = DateTime.Now;

                // split payload
                string[] payload = value.Split(new[] { '|' }, 2);
                if (payload.Length == 2)
                {
                    rfid = payload[0].Trim();
                    timeStr = payload[1].Trim();
                    DateTime.TryParse(timeStr, out eventTime);
                }

                try
                {
                    string name = GetNameFromRfid(rfid);
                    if (string.IsNullOrEmpty(name))
                        name = "Guest";

                    // ===== LOG TO LISTBOX =====
                    if (key.Equals("IN", StringComparison.OrdinalIgnoreCase))
                    {
                        listBox1.Items.Add(eventTime.ToString("HH:mm:ss") + " Welcome " + name);

                        // ⭐ write to DB
                        LogEntryToDb(rfid, eventTime);
                    }
                    else
                    {
                        listBox1.Items.Add(eventTime.ToString("HH:mm:ss") + " Goodbye " + name);

                        // ⭐ update DB
                        LogExitToDb(rfid, eventTime);
                    }

                    listBox1.TopIndex = listBox1.Items.Count - 1;

                    // ⭐ refresh analytics chart
                    LoadEntriesPerHourToday();
                }
                catch (Exception ex)
                {
                    listBox1.Items.Add(
                        DateTime.Now.ToString("HH:mm:ss") + " DB error: " + ex.Message);
                    listBox1.TopIndex = listBox1.Items.Count - 1;
                }

                return;
            }

            // Ignore noisy messages (DIST67, HB, etc.)
        }


        private void UpdateLot67Graphic(string state)
        {
            if (string.IsNullOrWhiteSpace(state))
                return;

            // prevent unnecessary redraw
            if (state.Equals(_lastLot67Ui, StringComparison.OrdinalIgnoreCase))
                return;

            _lastLot67Ui = state;

            // Update label text
            lblLot67Status.Text = "LOT 67\n" + state.ToUpper();

            // Change panel colour based on state
            if (state.Equals("FREE", StringComparison.OrdinalIgnoreCase))
            {
                pnlLot67.BackColor = System.Drawing.Color.LightGreen;
            }
            else if (state.Equals("PARKING", StringComparison.OrdinalIgnoreCase))
            {
                pnlLot67.BackColor = System.Drawing.Color.Khaki;
            }
            else if (state.Equals("OCCUPIED", StringComparison.OrdinalIgnoreCase))
            {
                pnlLot67.BackColor = System.Drawing.Color.LightCoral;
            }
            else
            {
                pnlLot67.BackColor = System.Drawing.Color.LightGray;
            }
        }

        // Call this once (e.g., in Form1_Load)
        private void SetupChart()
        {
            chart1.Series.Clear();
            chart1.ChartAreas.Clear();
            chart1.Titles.Clear();


            var area = new ChartArea("Main");

            // ⭐ CLEAN LOOK
            area.AxisX.Interval = 2;                 // show every 2 hours (less clutter)
            area.AxisX.Title = "Hour (Today)";
            area.AxisY.Title = "Entries";

            // ⭐ REMOVE HEAVY GRID
            area.AxisX.MajorGrid.Enabled = false;
            area.AxisX.MinorGrid.Enabled = false;

            area.AxisY.MajorGrid.LineColor = System.Drawing.Color.LightGray;
            area.AxisY.MajorGrid.LineDashStyle = ChartDashStyle.Dash;
            area.AxisY.MinorGrid.Enabled = false;

            // ⭐ better spacing
            area.AxisX.LabelStyle.Angle = -45;

            chart1.ChartAreas.Add(area);

            var s = new Series("Entries")
            {
                ChartType = SeriesChartType.Column,
                XValueType = ChartValueType.String
            };

            // ⭐ thicker bars (important!)
            s["PointWidth"] = "0.6";

            chart1.Series.Add(s);

            // ⭐ optional title (looks pro)
            chart1.Titles.Add("Carpark Entries Today");
            s.IsValueShownAsLabel = true;

        }


        // Log IN: insert a new row
        private void LogEntryToDb(string rfid, DateTime timeIn)
        {
            string name = GetNameFromRfid(rfid); // your existing DB lookup (MyUser)

            string sql = @"INSERT INTO dbo.CarParkLog (UniqueRFID, Name, TimeIn)VALUES (@rfid, @name, @timeIn);";

            using (SqlConnection conn = new SqlConnection(_connStr))
            using (SqlCommand cmd = new SqlCommand(sql, conn))
            {
                cmd.Parameters.AddWithValue("@rfid", rfid);
                cmd.Parameters.AddWithValue("@name", (object)name ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@timeIn", timeIn);
                conn.Open();
                cmd.ExecuteNonQuery();
            }
        }

        // Log OUT: update the latest open session (TimeOut is NULL)
        private void LogExitToDb(string rfid, DateTime timeOut)
        {
            string sql = @"
;WITH cte AS
(
    SELECT TOP (1) *
    FROM dbo.CarParkLog
    WHERE UniqueRFID = @rfid AND TimeOut IS NULL
    ORDER BY TimeIn DESC
)
UPDATE cte
SET TimeOut = @timeOut;";

            using (SqlConnection conn = new SqlConnection(_connStr))
            using (SqlCommand cmd = new SqlCommand(sql, conn))
            {
                cmd.Parameters.AddWithValue("@rfid", rfid);
                cmd.Parameters.AddWithValue("@timeOut", timeOut);
                conn.Open();
                cmd.ExecuteNonQuery();
            }
        }


        // Analytics 1: Entries per hour (today)
        private void LoadEntriesPerHourToday()
        {
            try
            {
                if (chart1.ChartAreas.Count == 0 || chart1.Series.IndexOf("Entries") == -1)
                    SetupChart();

                string sql = @"
SELECT DATEPART(HOUR, TimeIn) AS Hr, COUNT(*) AS Cnt
FROM dbo.CarParkLog
WHERE CAST(TimeIn AS DATE) = CAST(GETDATE() AS DATE)
GROUP BY DATEPART(HOUR, TimeIn)
ORDER BY Hr;";

                DataTable dt = new DataTable();

                using (SqlConnection conn = new SqlConnection(_connStr))
                using (SqlCommand cmd = new SqlCommand(sql, conn))
                using (SqlDataAdapter da = new SqlDataAdapter(cmd))
                {
                    conn.Open();
                    da.Fill(dt);
                }

                // Debug: confirm data exists
                listBox1.Items.Add(DateTime.Now.ToString("HH:mm:ss") + " Chart query rows=" + dt.Rows.Count);
                listBox1.TopIndex = listBox1.Items.Count - 1;

                var s = chart1.Series["Entries"];
                s.Points.Clear();

                Dictionary<int, int> map = new Dictionary<int, int>();
                foreach (DataRow r in dt.Rows)
                {
                    int hr = Convert.ToInt32(r["Hr"]);
                    int cnt = Convert.ToInt32(r["Cnt"]);
                    map[hr] = cnt;
                }

                for (int h = 6; h <= 22; h++)
                {
                    int cnt = map.ContainsKey(h) ? map[h] : 0;
                    s.Points.AddXY(h.ToString("00"), cnt);
                }
            }
            catch (Exception ex)
            {
                listBox1.Items.Add(DateTime.Now.ToString("HH:mm:ss") + " LoadEntries DB/Chart ERROR: " + ex.Message);
                listBox1.TopIndex = listBox1.Items.Count - 1;
            }
        }




        // Optional: simple KPI you can show in a label (avg duration today)
        private int GetAvgDurationTodayMinutes()
        {
            string sql = @"
SELECT AVG(CAST(DATEDIFF(MINUTE, TimeIn, TimeOut) AS FLOAT))
FROM dbo.CarParkLog
WHERE TimeOut IS NOT NULL
  AND CAST(TimeIn AS DATE) = CAST(GETDATE() AS DATE);";

            using (SqlConnection conn = new SqlConnection(_connStr))
            using (SqlCommand cmd = new SqlCommand(sql, conn))
            {
                conn.Open();
                object o = cmd.ExecuteScalar();
                if (o == null || o == DBNull.Value) return 0;
                return (int)Math.Round(Convert.ToDouble(o));
            }
        }

        private void ShowCarIcon(bool isEntering)
        {
            // YOU will replace these with your own images later
            // Example: picCar.Image = Properties.Resources.car_in;
            // Example: picCar.Image = Properties.Resources.car_out;

            _lastWasIn = isEntering;

            // If you haven't set images yet, it still won't crash
            // (picCar.Image can be null)
            pictureBox1.Visible = true;

         
        }

        private void tmrCarIcon_Tick(object sender, EventArgs e)
        {
            
            pictureBox1.Visible = false;
        }




        private void btnRefreshAnalytics_Click(object sender, EventArgs e)
        {
            LoadEntriesPerHourToday();
        }





        private void listBox1_SelectedIndexChanged(object sender, EventArgs e)
        {
            // intentionally empty
        }

        private void pnlLot67_Click(object sender, EventArgs e)
        {

        }

    
    }
}
