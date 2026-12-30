# Windows diagnostic. Never sends credentials or follows redirects to other domains.
$ErrorActionPreference='Stop'
$zone='keeper.lk'
$labels=@('www','bluesky','ritas',[guid]::NewGuid().ToString('N'),[guid]::NewGuid().ToString('N'))
foreach($type in 'NS','SOA','MX','TXT','A','AAAA','CNAME'){
    Resolve-DnsName $zone -Type $type -DnsOnly -ErrorAction SilentlyContinue |
        Select-Object Name,Type,TTL,NameHost,PrimaryServer,SerialNumber,NameExchange,Preference,IPAddress
}
foreach($label in 'asuid','asuid.www','_dmarc','_acme-challenge','mail'){
    $rr=if($label -eq 'mail'){'CNAME'}else{'TXT'}
    $records=Resolve-DnsName "$label.$zone" -Type $rr -DnsOnly -ErrorAction SilentlyContinue
    Write-Host "$label $rr answers" @($records | Where-Object Section -eq Answer).Count
}
foreach($dnsName in @($zone)+@($labels|ForEach-Object {"$_.$zone"})){
    Resolve-DnsName $dnsName -Type A -DnsOnly -ErrorAction SilentlyContinue | Select-Object Name,Type,NameHost,IPAddress
    foreach($scheme in 'http','https'){
        curl.exe -sS --max-time 12 -o NUL -w "$dnsName $scheme HTTP %{http_code} %{redirect_url}\n" "${scheme}://$dnsName/"
    }
    $tcp=New-Object System.Net.Sockets.TcpClient
    try {
        $tcp.Connect($dnsName,443)
        $tls=New-Object System.Net.Security.SslStream($tcp.GetStream(),$false)
        $tls.AuthenticateAsClient($dnsName)
        $cert=[System.Security.Cryptography.X509Certificates.X509Certificate2]::new($tls.RemoteCertificate)
        Write-Host "$dnsName expires UTC" $cert.NotAfter.ToUniversalTime()
        if($cert.NotAfter -lt (Get-Date).AddDays(30)){Write-Warning "Renew $dnsName"}
    } catch {Write-Warning "DNS or TLS failure for $dnsName"}
    finally {$tcp.Dispose()}
}
