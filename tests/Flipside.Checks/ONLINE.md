# 在线比赛测试

## 本机双端

```powershell
dotnet run -c Release --project tests/Flipside.Network.Checks
dotnet run -c Release --project tests/Flipside.Checks -- online
dotnet run -c Release --project tests/Flipside.Checks -- online-results
dotnet run -c Release --project tests/Flipside.Checks -- online-latency
```

延迟测试在本机启动正式 relay、按序转发的 WebSocket 代理和两个完整的游戏客户端。代理添加 0、50、100、200 ms RTT。非零档位在每个方向加入独立的均匀 ±12 ms 抖动，随机种子为 `40193`。这些档位不包含丢包。两端每 40 ms 更新一次，在第 130 至 365 帧记录停顿，每端注入 11 次左右方向键切换。

确认延迟从输入注入计时，到代理把对应的有序确认帧发给该客户端。画面延迟计到应用首次完成包含该帧的更新与软件绘制。停顿指连续两次推进比赛的绘制间隔超过 80 ms。输出包含每端的中位数、p95、最大值、推进频率及合并绘制的帧数。

下表是 Windows 本机一次前后对照。每个范围是两个客户端各自的中位数，停顿为两端合计，统计窗口约 9.4 秒。

| 增加的 RTT | 确认中位数，三帧 → 一帧 | 画面中位数，三帧 → 一帧 | 停顿次数 |
| --- | --- | --- | --- |
| 50 ms | 197–201 → 124–166 ms | 209–240 → 160–177 ms | 33 → 20 |
| 100 ms | 234–243 → 185–218 ms | 254–257 → 203–250 ms | 30 → 8 |
| 200 ms | 339–358 → 292–295 ms | 362–366 → 317–329 ms | 33 → 24 |

单帧起步在三个劣化档位保持 24.91–25.02 Hz。200 ms 档最长一次停顿从约 98 ms 增至约 127 ms。结果受操作系统调度影响。软件绘制计时止于进程内画面完成，屏幕扫描与显示器延迟需要独立测量。

使用最终物理修复后的 Release 构建另测一次。该轮与 Adobe 轨迹采集共用一台 Windows 电脑，使用相同种子和每端 11 次输入。表中保留双方各自的中位数。该轮原始输出位于发行工作区的 `outputs/network-latency.txt`。

| 增加的 RTT | 一号输入到画面 | 二号输入到画面 | 双方推进频率 |
| --- | ---: | ---: | ---: |
| 0 ms | 82.8 ms | 81.9 ms | 25.00 Hz |
| 50 ms | 238.7 ms | 212.8 ms | 24.64–24.68 Hz |
| 100 ms | 283.3 ms | 284.5 ms | 24.97–24.99 Hz |
| 200 ms | 281.4 ms | 280.8 ms | 24.89–24.91 Hz |

## 局域网双机

在 A 机启动 relay 和测试代理，第二条命令里的 `192.168.1.20` 换成 A 机实际的局域网地址。

```powershell
dotnet run -c Release --project tools/Flipside.Server -- --urls http://127.0.0.1:5088
dotnet run -c Release --project tests/Flipside.Checks -- online-proxy ws://127.0.0.1:5088/race http://192.168.1.20:5091 100 12 40193
```

在 A 机和 B 机分别启动下面的无界面客户端。两端使用同一个房间号。每 25 帧打印一次状态哈希，可对比两端的逐秒哈希和最终 `PASS` 行。分别用 `50` 或 `200` 重启代理即可复测另外两档，用图形版客户端连接同一个地址即可人工复测按键和画面体验。

```powershell
# A 机
dotnet run -c Release --project tests/Flipside.Peer.Checks -- ws://192.168.1.20:5091/race lan-test host
# B 机
dotnet run -c Release --project tests/Flipside.Peer.Checks -- ws://192.168.1.20:5091/race lan-test join
```
