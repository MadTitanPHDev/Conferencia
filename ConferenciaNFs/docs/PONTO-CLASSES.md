# Ponto para retomar — cadastro, classes e fila

Atualizado em 07/12/2026. Produção: **1.0.43**. A ordem abaixo é a combinada. Nada disto foi codificado, salvo o que a seção 4 marca como já no ar.

## Já no ar, e que este plano preserva

- Envio do amarelo a uma pessoa, com itens, motivo e link do print do Lightshot. Sem o link o envio não segue.
- Resposta com justificativa obrigatória. Ficar volta a nota para verde. Devolver entra na fila.
- Lembrete ao comprador a cada 2 horas, com o prazo da distribuidora quando rastreado. O volume do aviso fica entre 20% e 100%.
- Aviso de item vigiado só enquanto a nota está em branco.
- Faixa da conferência com o item devolvido ou o item enviado.
- Consulta CMED e comparação da nota com o pedido, na tela.
- Troca de fila simples, descrita na seção 4.

## 1. Cadastro e entrada

O cadastro de pessoas nasce vazio. O único usuário já gravado é o ADM, que vê tudo e responde qualquer divergência. Na primeira abertura o ADM define a senha. Novo cadastro pede nome, até duas classes e a senha. Nas aberturas seguintes a tela mostra o último nome deste PC e pede só a senha, com Trocar usuário e Novo cadastro. A senha fica como hash na pessoa. O ADM pode corrigir nome, classes e senha.

Classes: Conferência, Devolução, Perfumaria, Genéricos/Similares e Referência.

Quem usa este PC deixa de ser a escolha livre da visão. As pessoas já usadas no histórico (Rafael, Lais e as demais) permanecem inativas, para não quebrar as pendências antigas.

## 2. O que cada classe vê

- Conferência: Lojas, conferência da loja, fila de Devoluções e as duas pesquisas. Em Divergências acompanha e não responde.
- Devolução: Lojas, conferência, fila e as duas pesquisas.
- Perfumaria, Genéricos/Similares e Referência: Divergências da própria linha e as duas pesquisas, e respondem.
- Duas classes somam as duas visões. Conferência com Perfumaria responde só a linha de perfumaria.

O aplicativo separado dos compradores saiu do plano.

## 3. Envio

A conferência escolhe um dos dois: uma pessoa ou uma classe inteira. Para uma pessoa, a pendência fica só no nome dela. Para uma classe, todo mundo daquela classe vê a mesma nota, e a primeira resposta (Ficar ou Devolver) encerra para os outros e grava quem respondeu. Se duas pessoas responderem juntas, vale a primeira. Se ainda não houver ninguém na classe, a nota fica aberta para a conferência acompanhar.

O link do print continua obrigatório nesse envio.

## 4. Troca de fila

Na 1.0.43, com a pendência ainda aberta, a pessoa que a recebeu passa a nota para qualquer outra pessoa ativa. A nota continua amarela, com os mesmos itens, motivo, remetente e link do print. A lista mostra de quem ela foi passada. Depois de Ficar ou Devolver, a troca some. Se o destino já tem essa nota em aberto, a passagem é recusada.

Quando o login existir, a mesma ação permanece. A lista de destino passa a aceitar só quem tem classe que responde, ou o ADM. Y vê a nota mesmo que a linha do produto seja outra.

## Em espera, sem data

- Gravar a devolução na planilha do Google. O link do print já fica na pendência para essa etapa.
- Retry nas gravações do Postgres quando a conexão cai no meio.
- Faixas de quantidade da tabela Teuto e relatório de diferença de preço em lote.
- Roteamento da divergência pelo fabricante.
- Números do calendário no tema escuro ainda escuros. O ajuste que fechava o app foi revertido.
- Desempate do pedido pelo preço unitário da nota. O cruzamento atual permanece.
- Um PC da rede que não completa o SSL com o GitHub. É daquela máquina, não de uma versão nova.
