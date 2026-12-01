# ResurectPhone: keeps the N9 on time through Wi-Fi, in addition to the mobile network.
# Runs as root (upstart job resurectphone-time). Python 2.6 compatible.
# Every 15 minutes, when wlan0 has an address, asks an SNTP server for the time and,
# if the clock is off by more than 2 seconds, sets it through timed (sync-time.py),
# then puts timed back in automatic mode so that the mobile network keeps working too.
import os, socket, struct, sys, time

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
SERVERS = ['pool.ntp.org', 'time.google.com', 'time.cloudflare.com']
NTP_EPOCH = 2208988800
STATE = '/var/lib/resurectphone/time-wifi.state'

def online():
    try:
        return os.popen('/sbin/ifconfig wlan0 2>/dev/null').read().find('inet addr:') >= 0
    except Exception:
        return False

def sntp(host):
    sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    sock.settimeout(5)
    try:
        sent = time.time()
        sock.sendto('\x1b' + 47 * '\0', (host, 123))
        data = sock.recvfrom(48)[0]
        received = time.time()
    finally:
        sock.close()
    if len(data) < 48:
        raise IOError('short answer')
    seconds, fraction = struct.unpack('!II', data[40:48])
    if seconds == 0:
        raise IOError('server not synchronised')
    server = seconds - NTP_EPOCH + fraction / 4294967296.0
    return server + (received - sent) / 2.0

def note(text):
    try:
        f = open(STATE, 'w')
        f.write(time.strftime('%Y-%m-%d %H:%M:%S') + ' ' + text + '\n')
        f.close()
    except Exception:
        pass

def once():
    for host in SERVERS:
        try:
            now = sntp(host)
        except Exception:
            continue
        drift = now - time.time()
        if abs(drift) > 2:
            sync = __import__('sync_time')
            sync.set_clock(int(round(now)), True)
            note('corrige de %.0f s par %s' % (drift, host))
        else:
            note('a l heure (%s)' % host)
        return True
    note('aucun serveur de temps joignable')
    return False

def main():
    time.sleep(30)
    while True:
        if online():
            once()
            time.sleep(900)
        else:
            time.sleep(60)

if __name__ == '__main__':
    if len(sys.argv) > 1 and sys.argv[1] == 'once':
        sys.exit(0 if once() else 1)
    main()
