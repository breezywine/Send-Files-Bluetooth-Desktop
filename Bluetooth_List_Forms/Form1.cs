using InTheHand.Net;
using InTheHand.Net.Bluetooth;
using InTheHand.Net.Sockets;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Bluetooth_List_Forms
{
    public partial class Form1 : Form
    {

        
        public Form1()
        {
            InitializeComponent();
        }

        private BluetoothDeviceInfo[] devices;  
        // Contains list of all devices -> newly discovered + previous connected ;
        private BluetoothDeviceInfo connectedDevice;

        #region Find Devices
        private async void button1_Click(object sender, EventArgs e)
        {
            connectedDevice = null;
            button1.Enabled = false;
            button2.Enabled = false;
            button3.Enabled = false;
            listViewDevices.Items.Clear();

            progressBar1.Style = ProgressBarStyle.Marquee;
            progressBar1.MarqueeAnimationSpeed = 30;
            labelTransferStatus.Text = "Searching for Bluetooth devices...";

            try
            {
                devices = await Task.Run(() =>
                {
                    using (BluetoothClient client = new BluetoothClient())
                    {
                        return client.DiscoverDevices();         // find all devices in vicinity + also previously remembered device
                    }
                });

                listViewDevices.BeginUpdate();
                try
                {
                    foreach (var device in devices)
                    {
                        var row = new string[] { device.DeviceName, device.DeviceAddress.ToString() };
                        var lvi = new ListViewItem(row);
                        listViewDevices.Items.Add(lvi);         // Add them to ListView
                    }
                }
                finally
                {
                    listViewDevices.EndUpdate();
                }
            }
            catch (Exception ex)
            {
                devices = null;
                System.Diagnostics.Debug.WriteLine(ex.ToString());
                MessageBox.Show($"Failed to find devices: {ex.Message}");
            }
            finally
            {
                progressBar1.MarqueeAnimationSpeed = 0;
                progressBar1.Style = ProgressBarStyle.Blocks;
                progressBar1.Value = 0;
                labelTransferStatus.Text = string.Empty;
                button1.Enabled = true;
                UpdateButtonStates();
            }
        }

        private void listViewDevices_SelectedIndexChanged(object sender, EventArgs e)
        {
            UpdateButtonStates();
        }

        private void UpdateButtonStates()
        {
            bool hasDevices = devices != null && devices.Length > 0;
            button2.Enabled = hasDevices;

            if (listViewDevices.SelectedIndices.Count > 0 && connectedDevice != null)
            {
                BluetoothDeviceInfo selectedDevice = devices[listViewDevices.SelectedIndices[0]];
                button3.Enabled = Equals(selectedDevice.DeviceAddress, connectedDevice.DeviceAddress);
            }
            else
            {
                button3.Enabled = false;
            }
        }
        #endregion

        #region Called When Form is loaded
        static int count = 0;          //TimePass XD
        private void Form1_Load(object sender, EventArgs e)
        {
            count++;
        }
        #endregion

        //int index = listViewDevices.SelectedIndices[0];


        #region Connect
        private void button2_Click(object sender, EventArgs e)
        {
            if (listViewDevices.SelectedItems.Count > 0)
            {
                BluetoothDeviceInfo selectedDevice = devices[listViewDevices.SelectedIndices[0]];
                selectedDevice.Refresh();

                if (selectedDevice.Authenticated)
                {
                    connectedDevice = selectedDevice;
                    UpdateButtonStates();
                    MessageBox.Show(String.Format("Connected to {0}!", selectedDevice.DeviceName));
                    return;
                }

                if (MessageBox.Show(String.Format("Would you like to attempt to pair with {0}?", selectedDevice.DeviceName), "Pair Device", MessageBoxButtons.YesNo) == DialogResult.Yes)
                {
                    EventHandler<BluetoothWin32AuthenticationEventArgs> authHandler = new EventHandler<BluetoothWin32AuthenticationEventArgs>(handleAuthRequests);
                    using (BluetoothWin32Authentication authenticator = new BluetoothWin32Authentication(authHandler))
                    {
                        if (BluetoothSecurity.PairRequest(selectedDevice.DeviceAddress, null))
                        {
                            connectedDevice = selectedDevice;
                            UpdateButtonStates();
                            MessageBox.Show("We paired!");
                        }
                        else
                        {
                            connectedDevice = null;
                            UpdateButtonStates();
                            MessageBox.Show("Failed to pair!");
                        }
                    }
                }
            }
            else
            {
                MessageBox.Show("Select a Device to Connect");
            }

        }

        



        private void handleAuthRequests(object sender, BluetoothWin32AuthenticationEventArgs e)
        {
            switch (e.AuthenticationMethod)
            {
                case BluetoothAuthenticationMethod.Legacy:
                    MessageBox.Show("Legacy Authentication");
                    break;

                case BluetoothAuthenticationMethod.OutOfBand:
                    MessageBox.Show("Out of Band Authentication");
                    break;

                case BluetoothAuthenticationMethod.NumericComparison:
                    if (e.JustWorksNumericComparison == true)
                    {
                        MessageBox.Show("Just Works Numeric Comparison");
                    }
                    else
                    {
                        MessageBox.Show("Show User Numeric Comparison");
                        if (MessageBox.Show(e.NumberOrPasskeyAsString, "Pair Device", MessageBoxButtons.YesNo) == DialogResult.Yes)
                        {
                            e.Confirm = true;
                        }
                        else
                        {
                            e.Confirm = false;
                        }
                    }
                    break;

                case BluetoothAuthenticationMethod.PasskeyNotification:
                    MessageBox.Show("Passkey Notification");
                    break;

                case BluetoothAuthenticationMethod.Passkey:
                    MessageBox.Show("Passkey");
                    break;

                default:
                    MessageBox.Show("Event handled in some unknown way");
                    break;

            }
        }

        #endregion

        #region Send File
        private async void button3_Click(object sender, EventArgs e)
        {
            if (connectedDevice == null || this.listViewDevices.SelectedIndices.Count == 0)
            {
                MessageBox.Show("Please connect to a device first.");
                return;
            }

            BluetoothDeviceInfo device = devices[listViewDevices.SelectedIndices[0]];
            if (!Equals(device.DeviceAddress, connectedDevice.DeviceAddress))
            {
                MessageBox.Show("Please click Connect for the selected device first.");
                return;
            }

            string filePath;
            using (OpenFileDialog openFileDialog = new OpenFileDialog())
            {
                if (openFileDialog.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }

                filePath = openFileDialog.FileName;
            }

            string fileName = Path.GetFileName(filePath);
            bool isTransferring = true;

            button1.Enabled = false;
            button2.Enabled = false;
            button3.Enabled = false;
            progressBar1.Value = 0;
            labelTransferStatus.Text = $"Transferring '{fileName}'... 0%";

            // Progress<T> automatically marshals callbacks onto the WinForms UI thread
            IProgress<int> progress = new Progress<int>(percent =>
            {
                if (!isTransferring)
                {
                    return;
                }

                progressBar1.Value = percent;
                labelTransferStatus.Text = $"Transferring '{fileName}'... {percent}%";
            });

            try
            {
                string errorMessage = await Task.Run(() => SendFileWithProgress(device, filePath, progress));
                isTransferring = false;
                progressBar1.Value = 0;
                labelTransferStatus.Text = string.Empty;

                if (errorMessage != null)
                {
                    System.Diagnostics.Debug.WriteLine(errorMessage);
                    MessageBox.Show($"Failed to send file: {errorMessage}");
                }
                else
                {
                    MessageBox.Show("File sent successfully.");
                }
            }
            catch (Exception ex)
            {
                isTransferring = false;
                progressBar1.Value = 0;
                labelTransferStatus.Text = string.Empty;

                System.Diagnostics.Debug.WriteLine(ex.ToString());
                MessageBox.Show($"Failed to send file: {ex.Message}");
            }
            finally
            {
                isTransferring = false;
                progressBar1.Value = 0;
                labelTransferStatus.Text = string.Empty;
                button1.Enabled = true;
                UpdateButtonStates();
            }
        }

        private string SendFileWithProgress(BluetoothDeviceInfo device, string filePath, IProgress<int> progress)
        {
            device.Refresh();
            var records = device.GetServiceRecords(BluetoothService.ObexObjectPush);
            if (records.Length == 0)
            {
                return $"'{device.DeviceName}' is not accepting Bluetooth file transfers. " +
                       "Ensure it is in range and 'Receive files' is open on the target device.";
            }

            FileInfo fileInfo = new FileInfo(filePath);
            uint fileLength = (uint)fileInfo.Length;
            byte[] nameBytes = Encoding.BigEndianUnicode.GetBytes(Path.GetFileName(filePath) + "\0");

            using (BluetoothClient client = new BluetoothClient())
            {
                client.Connect(new BluetoothEndPoint(device.DeviceAddress, BluetoothService.ObexObjectPush));

                using (Stream stream = client.GetStream())
                {
                    // 1. OBEX CONNECT (version 1.0, max packet 8192 bytes)
                    byte[] connectPacket = { 0x80, 0x00, 0x07, 0x10, 0x00, 0x20, 0x00 };
                    stream.Write(connectPacket, 0, connectPacket.Length);

                    ushort remoteMaxPacket;
                    if (ReadObexResponse(stream, out remoteMaxPacket) != 0xA0)
                    {
                        return "OBEX CONNECT rejected by target device.";
                    }

                    // 2. OBEX PUT initial headers: Name (0x01) + Length (0xC3)
                    int nameHeaderLen = 3 + nameBytes.Length;
                    int initPacketLen = 3 + nameHeaderLen + 5;
                    byte[] initPacket = new byte[initPacketLen];
                    initPacket[0] = 0x02; // PUT (non-final)
                    initPacket[1] = (byte)(initPacketLen >> 8);
                    initPacket[2] = (byte)initPacketLen;
                    initPacket[3] = 0x01; // Name header
                    initPacket[4] = (byte)(nameHeaderLen >> 8);
                    initPacket[5] = (byte)nameHeaderLen;
                    Buffer.BlockCopy(nameBytes, 0, initPacket, 6, nameBytes.Length);

                    int lenOffset = 6 + nameBytes.Length;
                    initPacket[lenOffset] = 0xC3; // Length header
                    initPacket[lenOffset + 1] = (byte)(fileLength >> 24);
                    initPacket[lenOffset + 2] = (byte)(fileLength >> 16);
                    initPacket[lenOffset + 3] = (byte)(fileLength >> 8);
                    initPacket[lenOffset + 4] = (byte)fileLength;

                    stream.Write(initPacket, 0, initPacket.Length);
                    byte initResp = ReadObexResponse(stream, out _);
                    if (initResp != 0x90 && initResp != 0xA0)
                    {
                        return $"OBEX PUT header rejected (0x{initResp:X2}).";
                    }

                    // 3. Stream file body in OBEX chunks and report percentage
                    int maxChunkSize = Math.Min((int)remoteMaxPacket, 8192) - 6;
                    byte[] packet = new byte[maxChunkSize + 6];
                    long totalSent = 0;

                    using (FileStream fs = File.OpenRead(filePath))
                    {
                        bool isFinal;
                        do
                        {
                            int bytesRead = fs.Read(packet, 6, maxChunkSize);
                            if (bytesRead == 0 && fileInfo.Length > 0)
                            {
                                return "Unexpected end of file.";
                            }

                            totalSent += bytesRead;
                            isFinal = totalSent >= fileInfo.Length;

                            int packetLen = 6 + bytesRead;
                            int bodyHeaderLen = 3 + bytesRead;
                            packet[0] = isFinal ? (byte)0x82 : (byte)0x02; // PUT Final vs PUT
                            packet[1] = (byte)(packetLen >> 8);
                            packet[2] = (byte)packetLen;
                            packet[3] = isFinal ? (byte)0x49 : (byte)0x48; // End-of-Body vs Body
                            packet[4] = (byte)(bodyHeaderLen >> 8);
                            packet[5] = (byte)bodyHeaderLen;

                            stream.Write(packet, 0, packetLen);

                            byte putResp = ReadObexResponse(stream, out _);
                            byte expected = isFinal ? (byte)0xA0 : (byte)0x90;
                            if (putResp != expected)
                            {
                                return $"OBEX PUT failed with status 0x{putResp:X2}.";
                            }

                            int percent = fileInfo.Length == 0 ? 100 : (int)(totalSent * 100 / fileInfo.Length);
                            progress.Report(percent);
                        }
                        while (!isFinal);
                    }

                    // 4. OBEX DISCONNECT
                    byte[] disconnectPacket = { 0x81, 0x00, 0x03 };
                    stream.Write(disconnectPacket, 0, disconnectPacket.Length);
                    ReadObexResponse(stream, out _);
                }
            }

            return null;
        }

        private static byte ReadObexResponse(Stream stream, out ushort remoteMaxPacket)
        {
            remoteMaxPacket = 1024;
            byte[] header = new byte[3];
            if (!ReadExact(stream, header, 3))
            {
                return 0x00;
            }

            int packetLength = (header[1] << 8) | header[2];
            if (packetLength < 3)
            {
                return 0x00;
            }

            byte[] payload = new byte[packetLength - 3];
            if (payload.Length > 0 && !ReadExact(stream, payload, payload.Length))
            {
                return 0x00;
            }

            if (payload.Length >= 4)
            {
                remoteMaxPacket = (ushort)((payload[2] << 8) | payload[3]);
            }

            return header[0];
        }

        private static bool ReadExact(Stream stream, byte[] buffer, int count)
        {
            int offset = 0;
            while (offset < count)
            {
                int read = stream.Read(buffer, offset, count - offset);
                if (read == 0)
                {
                    return false;
                }

                offset += read;
            }

            return true;
        }
        #endregion

        #region Exit
        private void button4_Click(object sender, EventArgs e)
        {
            this.Close();
        }
        #endregion
    }
}
