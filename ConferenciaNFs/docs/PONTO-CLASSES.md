# Ponto para retomar — cadastro, classes e fila

Parado em 19/11/2026, antes de implementar. A ordem abaixo é a combinada.

## 1. Cadastro e entrada

O cadastro de pessoas nasce vazio. O único usuário já gravado é o ADM, que vê tudo e responde qualquer divergência. Na primeira abertura o ADM define a senha. Novo cadastro pede nome, até duas classes e a senha. Nas aberturas seguintes a tela mostra o último nome deste PC e pede só a senha, com Trocar usuário e Novo cadastro. A senha fica como hash na pessoa. O ADM pode corrigir nome, classes e senha.

Classes: Conferência, Devolução, Perfumaria, Genéricos/Similares e Referência.

## 2. O que cada classe vê

- Conferência: Lojas, conferência da loja, fila de Devoluções e as duas pesquisas. Em Divergências acompanha e não responde.
- Devolução: Lojas, conferência, fila e as duas pesquisas.
- Perfumaria, Genéricos/Similares e Referência: Divergências da própria linha e as duas pesquisas, e respondem.
- Duas classes somam as duas visões. Conferência com Perfumaria responde só a linha de perfumaria.

O aplicativo separado dos compradores sai do plano.

## 3. Envio

A conferência escolhe um dos dois: uma pessoa ou uma classe inteira. Para uma pessoa, a pendência fica só no nome dela. Para uma classe, todo mundo daquela classe vê a mesma nota, e a primeira resposta (Ficar ou Devolver) encerra para os outros e grava quem respondeu. Se duas pessoas responderem juntas, vale a primeira. Se ainda não houver ninguém na classe, a nota fica aberta para a conferência acompanhar.

## 4. Troca de fila

Com a pendência ainda aberta, o comprador X passa a nota para o comprador Y. A nota continua amarela, com os mesmos itens, motivo e remetente. Y vê essa nota e responde, mesmo que a linha do produto seja outra. Y precisa ser de uma classe que responde, ou o ADM. Depois da resposta, a troca não fica mais disponível.
